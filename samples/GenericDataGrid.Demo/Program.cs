using GenericDataGrid.Demo.Services;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddMudServices();
builder.Services.AddSingleton<ProductRepository>();
builder.Services.AddHttpClient();
builder.Services.AddMudServices();
var app = builder.Build();
app.UseStaticFiles();
app.UseAntiforgery();

app.MapGet("/api/products", (int page, int pageSize, string? search, string? sortColumn, string? sortOrder,
    string? filters, string? columnSearches, ProductRepository repo) =>
    repo.Query(page, pageSize, search ?? "", sortColumn ?? "", sortOrder ?? "", filters ?? "", columnSearches ?? ""));

app.MapRazorComponents<GenericDataGrid.Demo.Components.App>().AddInteractiveServerRenderMode();
app.Run();
