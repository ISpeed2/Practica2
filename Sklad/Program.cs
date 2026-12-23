using Npgsql;
using Sklad.Security;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();
builder.Services.AddScoped<Sklad.Data.ImportStore>();
builder.Services.AddScoped<Sklad.Data.Warehouse>();
builder.Services.AddSkladAccess(builder.Configuration);
var connection = builder.Configuration.GetConnectionString("Sklad")
    ?? throw new InvalidOperationException("Set ConnectionStrings__Sklad before startup.");
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connection));

var app = builder.Build();
app.UseStaticFiles();
app.UseSkladAccess();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.Run();
