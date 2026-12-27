using GenericDataGrid.Models;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using System.Text.Json;
using MudBlazor;

namespace GenericDataGrid.Components;

public partial class GenericDataGrid<TItem> : IAsyncDisposable
{
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Parameter, EditorRequired] public IReadOnlyList<GridColumn<TItem>> Columns { get; set; } = [];
    [Parameter, EditorRequired] public Func<GridRequest, Task<GridResult<TItem>>> LoadData { get; set; } = default!;
    [Parameter] public EventCallback<TItem> RowClick { get; set; }
    [Parameter] public RenderFragment? ToolbarContent { get; set; }
    [Parameter] public bool Dense { get; set; } = true;
    [Parameter] public bool Compact { get; set; }
    [Parameter] public string? Height { get; set; }
    [Parameter] public int InitialPageSize { get; set; } = 10;
    [Parameter] public string? VisibilityStorageKey { get; set; }

    private List<TItem> _items = [];
    private List<GridColumn<TItem>> _orderedColumns = [];
    private bool _loading;
    private int _totalCount;
    private int _totalPages = 1;
    private string? _error;
    private string _search = "";
    private string _sortColumn = "";
    private string _sortOrder = "";
    private readonly Dictionary<string, FilterData> _filters = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _visibleColumns = new(StringComparer.OrdinalIgnoreCase);
    private bool _visibilityInitialized;
    private GridRequest _request = new();
    private IJSObjectReference? _storageModule;

    private sealed class ColumnSettings
    {
        public List<string>? VisibleColumns { get; set; }
        public List<string>? ColumnOrder { get; set; }
    }

    protected override void OnParametersSet()
    {
        if (!_visibilityInitialized)
        {
            _orderedColumns = Columns.ToList();
            _visibleColumns = Columns.Where(c => !c.Hideable || c.Visible).Select(c => c.ColumnName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            _visibilityInitialized = true;
        }

        if (_request.Pagination.PageSize <= 0)
            _request = new GridRequest { Pagination = new(1, InitialPageSize, "") };
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;

        await RestoreColumnVisibilityAsync();
        await ReloadAsync();
    }

    private async Task RestoreColumnVisibilityAsync()
    {
        if (string.IsNullOrWhiteSpace(VisibilityStorageKey))
            return;

        try
        {
            _storageModule = await JS.InvokeAsync<IJSObjectReference>(
                "import", "./_content/GenericDataGrid/genericDataGrid.js");

            var json = await _storageModule.InvokeAsync<string?>("getItem", VisibilityStorageKey);
            if (!string.IsNullOrWhiteSpace(json))
            {
                using var document = JsonDocument.Parse(json);

                // Backward compatibility: older versions stored only the visible-column array.
                if (document.RootElement.ValueKind == JsonValueKind.Array)
                {
                    var savedColumns = JsonSerializer.Deserialize<HashSet<string>>(json);
                    if (savedColumns is not null)
                        RestoreVisibleColumns(savedColumns);
                }
                else if (document.RootElement.ValueKind == JsonValueKind.Object)
                {
                    var settings = JsonSerializer.Deserialize<ColumnSettings>(json);
                    if (settings is not null)
                    {
                        if (settings.ColumnOrder is not null)
                            ApplyColumnOrder(settings.ColumnOrder);

                        if (settings.VisibleColumns is not null)
                            RestoreVisibleColumns(settings.VisibleColumns);
                    }
                }
            }

            await InvokeAsync(StateHasChanged);
        }
        catch (JsonException)
        {
            // Invalid persisted data is ignored; the default column selection remains active.
        }
        catch (InvalidOperationException)
        {
            // JS interop may be unavailable during prerendering.
        }
    }

    private void RestoreVisibleColumns(IEnumerable<string> savedColumns)
    {
        var allowedColumns = Columns
            .Where(c => c.Hideable)
            .Select(c => c.ColumnName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        _visibleColumns = savedColumns
            .Where(allowedColumns.Contains)
            .Concat(Columns.Where(c => !c.Hideable).Select(c => c.ColumnName))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private async Task PersistColumnSettingsAsync()
    {
        if (string.IsNullOrWhiteSpace(VisibilityStorageKey) || _storageModule is null)
            return;

        var settings = new ColumnSettings
        {
            VisibleColumns = _visibleColumns.ToList(),
            ColumnOrder = _orderedColumns.Select(c => c.ColumnName).ToList()
        };

        var json = JsonSerializer.Serialize(settings);
        await _storageModule.InvokeVoidAsync("setItem", VisibilityStorageKey, json);
    }

    private void ApplyColumnOrder(IReadOnlyCollection<string> savedOrder)
    {
        var movableColumns = _orderedColumns
            .Where(c => c.Reorderable)
            .ToDictionary(c => c.ColumnName, StringComparer.OrdinalIgnoreCase);

        var orderedMovable = savedOrder
            .Where(movableColumns.ContainsKey)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(name => movableColumns[name])
            .Concat(_orderedColumns.Where(c => c.Reorderable &&
                !savedOrder.Contains(c.ColumnName, StringComparer.OrdinalIgnoreCase)))
            .ToList();

        var nextMovable = 0;
        for (var i = 0; i < _orderedColumns.Count; i++)
        {
            if (_orderedColumns[i].Reorderable)
                _orderedColumns[i] = orderedMovable[nextMovable++];
        }
    }

    private async Task ColumnOrderChanged(List<string> order)
    {
        ApplyColumnOrder(order);

        await PersistColumnSettingsAsync();

        await InvokeAsync(StateHasChanged);
    }

    private FilterData? GetFilter(string columnName) => _filters.TryGetValue(columnName, out var filter) ? filter : null;

    private async Task ReloadAsync()
    {
        if (_loading) return;
        _loading = true;
        _error = null;
        try
        {
            _request = new GridRequest
            {
                Pagination = new(_request.Pagination.Page, _request.Pagination.PageSize, _search),
                Sort = new(_sortOrder, _sortColumn),
                Filters = _filters.Values.Where(f => f.IsActive).ToList()
            };
            var result = await LoadData(_request);
            _items = result.Items.ToList();
            _totalCount = result.TotalCount;
            _totalPages = Math.Max(1, result.TotalPages);
            if (result.Page > 0) _request.Pagination = _request.Pagination with { Page = result.Page };
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            _items = [];
        }
        finally
        {
            _loading = false;
            await InvokeAsync(StateHasChanged);
        }
    }

    private async Task SearchChanged(string? value)
    {
        _search = value ?? "";
        _request.Pagination = _request.Pagination with { Page = 1 };
        await ReloadAsync();
    }

    private async Task SearchKeyUp(KeyboardEventArgs args)
    {
        if (args.Key == "Enter")
        {
            _request.Pagination = _request.Pagination with { Page = 1 };
            await ReloadAsync();
        }
    }

    private async Task PageChanged(int page)
    {
        _request.Pagination = _request.Pagination with { Page = Math.Max(1, page) };
        await ReloadAsync();
    }

    private async Task PageSizeChanged(int pageSize)
    {
        _request.Pagination = _request.Pagination with { Page = 1, PageSize = pageSize };
        await ReloadAsync();
    }

    private async Task SortChanged((string SortOrder, string ColumnName) sortData)
    {
        _sortOrder = sortData.SortOrder;
        _sortColumn = sortData.ColumnName;
        _request.Pagination = _request.Pagination with { Page = 1 };
        await ReloadAsync();
    }

    private async Task FilterChanged(FilterData filter)
    {
        if (filter.IsActive) _filters[filter.ColumnName] = filter;
        else _filters.Remove(filter.ColumnName);
        _request.Pagination = _request.Pagination with { Page = 1 };
        await ReloadAsync();
    }

    private async Task VisibilityChanged(HashSet<string> visible)
    {
        var hideableColumns = Columns
            .Where(c => c.Hideable && c.Visible)
            .Select(c => c.ColumnName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        _visibleColumns = visible
            .Where(hideableColumns.Contains)
            .Concat(Columns.Where(c => !c.Hideable).Select(c => c.ColumnName))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        await PersistColumnSettingsAsync();
        await InvokeAsync(StateHasChanged);
    }

    public async ValueTask DisposeAsync()
    {
        if (_storageModule is null)
            return;

        try
        {
            await _storageModule.DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
            // The Blazor Server circuit may already be disconnected.
        }
    }

    private Task HandleRowClick(TableRowClickEventArgs<TItem> args) => RowClick.InvokeAsync(args.Item);
}
