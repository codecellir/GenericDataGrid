using GenericDataGrid.Models;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using MudBlazor;

namespace GenericDataGrid.Components;

public partial class GenericDataGrid<TItem>
{
    [Parameter, EditorRequired] public IReadOnlyList<GridColumn<TItem>> Columns { get; set; } = [];
    [Parameter, EditorRequired] public Func<GridRequest, Task<GridResult<TItem>>> LoadData { get; set; } = default!;
    [Parameter] public EventCallback<TItem> RowClick { get; set; }
    [Parameter] public RenderFragment? ToolbarContent { get; set; }
    [Parameter] public bool Dense { get; set; } = true;
    [Parameter] public int InitialPageSize { get; set; } = 10;

    private List<TItem> _items = [];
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

    protected override void OnParametersSet()
    {
        if (!_visibilityInitialized)
        {
            _visibleColumns = Columns.Select(c => c.ColumnName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            _visibilityInitialized = true;
        }

        if (_request.Pagination.PageSize <= 0)
            _request = new GridRequest { Pagination = new(1, InitialPageSize, "") };
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender) await ReloadAsync();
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

    private Task VisibilityChanged(HashSet<string> visible)
    {
        _visibleColumns = new HashSet<string>(visible, StringComparer.OrdinalIgnoreCase);
        return InvokeAsync(StateHasChanged);
    }

    private Task HandleRowClick(TableRowClickEventArgs<TItem> args) => RowClick.InvokeAsync(args.Item);
}
