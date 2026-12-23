using ClosedXML.Excel;
using Sklad.Data;

namespace Sklad.Data.Tests;

public class ImportTests
{
    private static ExcelReader Parse(Action<XLWorkbook> change)
    {
        using var book = new XLWorkbook();
        var suppliers = book.AddWorksheet("Поставщики");
        suppliers.Cell("B4").Value = "ИНН";
        suppliers.Cell("B5").Value = "123";
        suppliers.Cell("C5").Value = "Завод";
        suppliers.Cell("F5").Value = 4.5;
        var goods = book.AddWorksheet("Товары");
        goods.Cell("B4").Value = "Артикул";
        goods.Cell("B5").Value = "ART-1001";
        goods.Cell("C5").Value = "Дрель";
        goods.Cell("D5").Value = "Инструменты";
        goods.Cell("E5").Value = "шт";
        goods.Cell("F5").Value = 0;
        goods.Cell("G5").Value = 10.25;
        goods.Cell("H5").Value = "Завод";
        goods.Cell("I5").Value = "2026-12-01";
        book.AddWorksheet("IP-доступ").Cell("B4").Value = "IP-адрес";
        change(book);
        using var stream = new MemoryStream();
        book.SaveAs(stream);
        stream.Position = 0;
        return ExcelReader.Read(stream, new DateOnly(2026,12,23));
    }

    [Fact]
    public void ZeroStockIsValidForImport()
    {
        var result = Parse(_ => {});
        Assert.Empty(result.Errors);
        Assert.Equal(0, Assert.Single(result.Products).Stock);
    }

    [Theory]
    [InlineData("F5", "-5", "Остаток")]
    [InlineData("F5", "1.5", "Остаток")]
    [InlineData("G5", "0", "Цена")]
    [InlineData("B5", "BAD", "артикул")]
    [InlineData("H5", "Нет", "поставщик")]
    [InlineData("I5", "2026-12-24", "дата")]
    public void RejectsInvalidField(string cell, string value, string reason)
    {
        var result = Parse(b => b.Worksheet("Товары").Cell(cell).Value = value);
        Assert.Empty(result.Products);
        var issue = Assert.Single(result.Errors);
        Assert.Equal(5, issue.Row);
        Assert.Contains(reason, issue.Reason);
    }

    [Fact]
    public void KeepsFirstSkuAndReportsDuplicate()
    {
        var result = Parse(b => {
            var sheet = b.Worksheet("Товары");
            sheet.Range("B5:I5").CopyTo(sheet.Cell("B6"));
        });
        Assert.Single(result.Products);
        var issue = Assert.Single(result.Errors);
        Assert.Equal(6, issue.Row);
        Assert.Contains("Повтор", issue.Reason);
    }

    [Fact]
    public void InvalidSupplierRejectsDependentProduct()
    {
        var result = Parse(b => b.Worksheet("Поставщики").Cell("F5").Value = 6);
        Assert.Empty(result.Suppliers);
        Assert.Empty(result.Products);
        Assert.Equal(2, result.Errors.Count);
    }

    [Fact]
    public void ChecksIpWithoutDroppingProducts()
    {
        var result = Parse(b => {
            var sheet = b.Worksheet("IP-доступ");
            sheet.Cell("B5").Value = "192.168.1.1";
            sheet.Cell("B6").Value = "192.168.1.1";
            sheet.Cell("B7").Value = "300.1.1.1";
        });
        Assert.Single(result.Products);
        Assert.Equal(new[] {6,7}, result.Errors.Select(e => e.Row));
    }
}
