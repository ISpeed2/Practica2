using Npgsql;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();
builder.Services.AddScoped<Sklad.Data.ImportStore>();
builder.Services.AddScoped<Sklad.Data.Warehouse>();
var connection = builder.Configuration.GetConnectionString("Sklad")
    ?? throw new InvalidOperationException("Set ConnectionStrings__Sklad before startup.");
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connection));

var app = builder.Build();
if (System.Net.IPAddress.TryParse(builder.Configuration["TrustedProxy"], out var proxy))
{
    var options = new ForwardedHeadersOptions
    {
        ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor,
        ForwardLimit = 1
    };
    options.KnownProxies.Add(proxy);
    app.UseForwardedHeaders(options);
}
app.UseStaticFiles();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.Run();
