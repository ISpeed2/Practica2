using ClosedXML.Excel;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Sklad.Data;

public record Issue(string Sheet, int Row, string Reason);
public record Supplier(string Inn, string Name, string City, string Phone, decimal Rating);
public record Product(int Row, string Sku, string Name, string Category, string Unit,
    int Stock, decimal Price, string Supplier, DateOnly Delivery);

public class ExcelReader
{
    public Dictionary<string,Supplier> Suppliers { get; } = new();
    public List<Product> Products { get; } = [];
    public List<Issue> Errors { get; } = [];

    static IEnumerable<IXLRow> Rows(XLWorkbook book, string name, string header)
    {
        if (!book.TryGetWorksheet(name, out var sheet) || Text(sheet.Row(4),1) != header)
            throw new InvalidDataException($"Проверьте лист «{name}» и заголовки в строке 4.");
        return sheet.RowsUsed().Where(r => r.RowNumber() >= 5 &&
            !Text(r,1).StartsWith("В файле намеренно есть некорректные строки"));
    }

    // В шаблоне столбец A пустой, первое поле находится в B.
    static string Text(IXLRow row, int i) => row.Cell(i + 1).GetString().Trim();
    static decimal Number(IXLRow row, int i) =>
        decimal.TryParse(Text(row,i).Replace(',','.'), NumberStyles.AllowDecimalPoint |
            NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : -1;

    public static ExcelReader Read(Stream stream, DateOnly today)
    {
        using var book = new XLWorkbook(stream);
        var result = new ExcelReader();
        var inns = new HashSet<string>();
        foreach (var r in Rows(book,"Поставщики","ИНН"))
        {
            var inn = Text(r,1);
            var name = Text(r,2);
            var rating = Number(r,5);
            if (rating is < 1 or > 5 || inn == "" || name == "" ||
                result.Suppliers.ContainsKey(name) || !inns.Add(inn))
                result.Errors.Add(new("Поставщики",r.RowNumber(),"Проверьте уникальность ИНН и названия, рейтинг от 1 до 5"));
            else result.Suppliers.Add(name,new(inn,name,Text(r,3),Text(r,4),rating));
        }

        var codes = new HashSet<string>();
        foreach (var r in Rows(book,"Товары","Артикул"))
        {
            var sku = Text(r,1);
            var price = Number(r,6);
            var supplier = Text(r,7);
            var problems = new List<string>();
            if (!Regex.IsMatch(sku, "^ART-[0-9]{4}$")) problems.Add("Нужен артикул ART-####");
            else if (codes.Contains(sku)) problems.Add("Повтор артикула");
            if (!int.TryParse(Text(r,5),out var stock) || stock < 0)
                problems.Add($"Остаток «{Text(r,5)}» должен быть целым и неотрицательным");
            if (price <= 0 || price >= 1000000000000m || decimal.Round(price,2) != price)
                problems.Add($"Цена «{Text(r,6)}» должна быть положительной, до двух знаков после запятой");
            if (!result.Suppliers.ContainsKey(supplier)) problems.Add("Неизвестный поставщик");
            var date = r.Cell(9).DataType == XLDataType.DateTime
                ? DateOnly.FromDateTime(r.Cell(9).GetDateTime())
                : DateOnly.TryParseExact(Text(r,8),"yyyy-MM-dd",CultureInfo.InvariantCulture,
                    DateTimeStyles.None,out var d) ? d : default;
            if (date == default || date > today) problems.Add("Нужна дата ГГГГ-ММ-ДД не позже сегодняшней");
            if (problems.Count > 0)
                result.Errors.Add(new("Товары",r.RowNumber(),sku + ": " + string.Join("; ",problems)));
            else
            {
                codes.Add(sku);
                result.Products.Add(new(r.RowNumber(),sku,Text(r,2),Text(r,3),Text(r,4),stock,price,supplier,date));
            }
        }

        // Список из примера проверяем, но не выдаём права из загруженного файла.
        var addresses = new HashSet<string>();
        foreach (var r in Rows(book,"IP-доступ","IP-адрес"))
        {
            var ip = Text(r,1);
            if (!System.Net.IPAddress.TryParse(ip,out var parsed) ||
                parsed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork ||
                parsed.ToString() != ip || !addresses.Add(ip))
                result.Errors.Add(new("IP-доступ",r.RowNumber(),"Некорректный или повторный IPv4"));
        }
        return result;
    }
}
