using ClosedXML.Excel;
using GenericDataGrid.Models;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using MudBlazor;
using System.Globalization;
using System.Text.Json;

namespace GenericDataGrid.Components;

public partial class GenericDataGrid<TItem> : IAsyncDisposable
{
    private const string JavaScriptModulePath = "./_content/GenericDataGrid/genericDataGrid.js";
    private const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Parameter, EditorRequired] public IReadOnlyList<GridColumn<TItem>> Columns { get; set; } = [];
    [Parameter, EditorRequired] public Func<GridRequest, Task<GridResult<TItem>>> LoadData { get; set; } = default!;
    [Parameter] public EventCallback<TItem> RowClick { get; set; }
    [Parameter] public RenderFragment? ToolbarContent { get; set; }
    [Parameter] public bool Dense { get; set; } = true;
    [Parameter] public bool Compact { get; set; }
    [Parameter] public bool Virtualize { get; set; }
    [Parameter] public float ItemSize { get; set; }
    [Parameter] public int OverscanCount { get; set; } = 3;
    [Parameter] public string? Height { get; set; }
    [Parameter] public int InitialPageSize { get; set; } = 10;
    [Parameter] public int ExportPageSize { get; set; } = 100;
    [Parameter] public string? VisibilityStorageKey { get; set; }
    [Parameter] public string? SettingsStorageKey { get; set; }

    private List<TItem> _items = [];
    private List<GridColumn<TItem>> _orderedColumns = [];
    private bool _loading;
    private bool _exporting;
    private int _totalCount;
    private int _totalPages = 1;
    private string? _error;
    private string? _exportError;
    private string _search = "";
    private string _sortColumn = "";
    private string _sortOrder = "";
    private readonly Dictionary<string, FilterData> _filters = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _visibleColumns = new(StringComparer.OrdinalIgnoreCase);
    private bool _visibilityInitialized;
    private GridRequest _request = new();
    private IJSObjectReference? _storageModule;
    private readonly SemaphoreSlim _loadDataLock = new(1, 1);

    private string? EffectiveSettingsStorageKey =>
        !string.IsNullOrWhiteSpace(SettingsStorageKey) ? SettingsStorageKey : VisibilityStorageKey;

    private float EffectiveItemSize => ItemSize > 0 ? ItemSize : (Compact ? 36f : 50f);

    private sealed class GridUserSettings
    {
        public List<string>? VisibleColumns { get; set; }
        public List<string>? ColumnOrder { get; set; }
        public int? Page { get; set; }
        public int? PageSize { get; set; }
        public string? SearchTerm { get; set; }
        public string? SortColumn { get; set; }
        public string? SortOrder { get; set; }
        public List<FilterData>? Filters { get; set; }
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

        await RestoreSettingsAsync();
        await ReloadAsync();
    }

    private async Task RestoreSettingsAsync()
    {
        if (string.IsNullOrWhiteSpace(EffectiveSettingsStorageKey))
            return;

        try
        {
            _storageModule = await JS.InvokeAsync<IJSObjectReference>("import", JavaScriptModulePath);

            var json = await _storageModule.InvokeAsync<string?>("getItem", EffectiveSettingsStorageKey);
            if (!string.IsNullOrWhiteSpace(json))
            {
                using var document = JsonDocument.Parse(json);

                // Backward compatibility with the original localStorage format (a string array).
                if (document.RootElement.ValueKind == JsonValueKind.Array)
                {
                    var savedColumns = JsonSerializer.Deserialize<HashSet<string>>(json);
                    if (savedColumns is not null)
                        RestoreVisibleColumns(savedColumns);
                }
                else if (document.RootElement.ValueKind == JsonValueKind.Object)
                {
                    var settings = JsonSerializer.Deserialize<GridUserSettings>(json);
                    if (settings is not null)
                    {
                        if (settings.ColumnOrder is not null)
                            ApplyColumnOrder(settings.ColumnOrder);

                        if (settings.VisibleColumns is not null)
                            RestoreVisibleColumns(settings.VisibleColumns);

                        _search = settings.SearchTerm ?? "";
                        _sortColumn = settings.SortColumn ?? "";
                        _sortOrder = settings.SortOrder ?? "";
                        _filters.Clear();

                        foreach (var filter in settings.Filters ?? [])
                        {
                            if (!string.IsNullOrWhiteSpace(filter.ColumnName) && filter.IsActive)
                                _filters[filter.ColumnName] = filter;
                        }

                        var pageSize = settings.PageSize.GetValueOrDefault(InitialPageSize);
                        _request = new GridRequest
                        {
                            Pagination = new(
                                Math.Max(1, settings.Page.GetValueOrDefault(1)),
                                Math.Max(1, pageSize),
                                _search),
                            Sort = new(_sortOrder, _sortColumn),
                            Filters = _filters.Values.ToList()
                        };
                    }
                }
            }

            await InvokeAsync(StateHasChanged);
        }
        catch (JsonException)
        {
            // Invalid persisted data is ignored; the default grid settings remain active.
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

    private async Task PersistSettingsAsync()
    {
        if (string.IsNullOrWhiteSpace(EffectiveSettingsStorageKey) || _storageModule is null)
            return;

        var settings = new GridUserSettings
        {
            VisibleColumns = _visibleColumns.ToList(),
            ColumnOrder = _orderedColumns.Select(c => c.ColumnName).ToList(),
            Page = _request.Pagination.Page,
            PageSize = _request.Pagination.PageSize,
            SearchTerm = _search,
            SortColumn = _sortColumn,
            SortOrder = _sortOrder,
            Filters = _filters.Values.Where(f => f.IsActive).ToList()
        };

        var json = JsonSerializer.Serialize(settings);
        await _storageModule.InvokeVoidAsync("setItem", EffectiveSettingsStorageKey, json);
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
        await PersistSettingsAsync();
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
            var result = await LoadDataSafelyAsync(_request);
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

    private async Task<GridResult<TItem>> LoadDataSafelyAsync(GridRequest request)
    {
        await _loadDataLock.WaitAsync();
        try
        {
            return await LoadData(request);
        }
        finally
        {
            _loadDataLock.Release();
        }
    }

    private async Task SearchChanged(string? value)
    {
        _search = value ?? "";
        _request.Pagination = _request.Pagination with { Page = 1 };
        await ReloadAsync();
        await PersistSettingsAsync();
    }

    private async Task SearchKeyUp(KeyboardEventArgs args)
    {
        if (args.Key == "Enter")
        {
            _request.Pagination = _request.Pagination with { Page = 1 };
            await ReloadAsync();
            await PersistSettingsAsync();
        }
    }

    private async Task PageChanged(int page)
    {
        _request.Pagination = _request.Pagination with { Page = Math.Max(1, page) };
        await ReloadAsync();
        await PersistSettingsAsync();
    }

    private async Task PageSizeChanged(int pageSize)
    {
        _request.Pagination = _request.Pagination with { Page = 1, PageSize = pageSize };
        await ReloadAsync();
        await PersistSettingsAsync();
    }

    private async Task SortChanged((string SortOrder, string ColumnName) sortData)
    {
        _sortOrder = sortData.SortOrder;
        _sortColumn = sortData.ColumnName;
        _request.Pagination = _request.Pagination with { Page = 1 };
        await ReloadAsync();
        await PersistSettingsAsync();
    }

    private async Task FilterChanged(FilterData filter)
    {
        if (filter.IsActive) _filters[filter.ColumnName] = filter;
        else _filters.Remove(filter.ColumnName);
        _request.Pagination = _request.Pagination with { Page = 1 };
        await ReloadAsync();
        await PersistSettingsAsync();
    }

    private async Task VisibilityChanged(HashSet<string> visible)
    {
        var hideableColumns = Columns
            .Where(c => c.Hideable)
            .Select(c => c.ColumnName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        _visibleColumns = visible
            .Where(hideableColumns.Contains)
            .Concat(Columns.Where(c => !c.Hideable).Select(c => c.ColumnName))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        await PersistSettingsAsync();
        await InvokeAsync(StateHasChanged);
    }

    private async Task ExportExcelAsync()
    {
        if (_exporting) return;

        _exporting = true;
        _exportError = null;
        await InvokeAsync(StateHasChanged);

        try
        {
            var exportColumns = _orderedColumns
                .Where(c => !c.Hideable || _visibleColumns.Contains(c.ColumnName))
                .ToList();

            if (exportColumns.Count == 0)
                throw new InvalidOperationException("ستونی برای خروجی انتخاب نشده است.");

            var pageSize = Math.Clamp(ExportPageSize, 1, 10000);
            var searchSnapshot = _search;
            var sortColumnSnapshot = _sortColumn;
            var sortOrderSnapshot = _sortOrder;
            var filtersSnapshot = _filters.Values
                .Where(f => f.IsActive)
                .Select(f => new FilterData
                {
                    ColumnName = f.ColumnName,
                    Type = f.Type,
                    Operation = f.Operation,
                    Value = f.Value,
                    Value2 = f.Value2,
                    IsActive = f.IsActive
                })
                .ToList();

            var firstResult = await LoadDataSafelyAsync(CreateExportRequest(
                1, pageSize, searchSnapshot, sortColumnSnapshot, sortOrderSnapshot, filtersSnapshot));
            var totalPages = Math.Max(1, firstResult.TotalPages);

            using var workbook = new XLWorkbook();
            var worksheet = workbook.Worksheets.Add("Data");

            for (var columnIndex = 0; columnIndex < exportColumns.Count; columnIndex++)
            {
                var cell = worksheet.Cell(1, columnIndex + 1);
                cell.Value = exportColumns[columnIndex].Title;
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.LightGray;
            }

            var nextRow = 2;
            WriteExportRows(worksheet, exportColumns, firstResult.Items, ref nextRow);

            for (var page = 2; page <= totalPages; page++)
            {
                var result = await LoadDataSafelyAsync(CreateExportRequest(
                    page, pageSize, searchSnapshot, sortColumnSnapshot, sortOrderSnapshot, filtersSnapshot));
                WriteExportRows(worksheet, exportColumns, result.Items, ref nextRow);
            }

            worksheet.SheetView.FreezeRows(1);
            worksheet.RangeUsed()?.SetAutoFilter();
            worksheet.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);

            _storageModule ??= await JS.InvokeAsync<IJSObjectReference>("import", JavaScriptModulePath);
            var fileName = $"GenericDataGrid_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx";
            await _storageModule.InvokeVoidAsync(
                "downloadFile",
                fileName,
                ExcelContentType,
                Convert.ToBase64String(stream.ToArray()));
        }
        catch (Exception ex)
        {
            _exportError = $"تهیه فایل Excel ناموفق بود: {ex.Message}";
        }
        finally
        {
            _exporting = false;
            await InvokeAsync(StateHasChanged);
        }
    }

    private static GridRequest CreateExportRequest(
        int page,
        int pageSize,
        string search,
        string sortColumn,
        string sortOrder,
        List<FilterData> filters) => new()
    {
        Pagination = new(page, pageSize, search),
        Sort = new(sortOrder, sortColumn),
        Filters = filters
    };

    private static void WriteExportRows(
        IXLWorksheet worksheet,
        IReadOnlyList<GridColumn<TItem>> columns,
        IEnumerable<TItem> items,
        ref int nextRow)
    {
        foreach (var item in items)
        {
            for (var columnIndex = 0; columnIndex < columns.Count; columnIndex++)
            {
                var value = columns[columnIndex].ValueSelector?.Invoke(item);
                SetExcelCellValue(worksheet.Cell(nextRow, columnIndex + 1), value);
            }

            nextRow++;
        }
    }

    private static void SetExcelCellValue(IXLCell cell, object? value)
    {
        switch (value)
        {
            case null:
                cell.Value = string.Empty;
                break;
            case bool boolean:
                cell.Value = boolean;
                break;
            case DateTime dateTime:
                cell.Value = dateTime;
                break;
            case DateTimeOffset dateTimeOffset:
                cell.Value = dateTimeOffset.DateTime;
                break;
            case decimal number:
                cell.Value = number;
                break;
            case byte or sbyte or short or ushort or int or uint or long or ulong:
                cell.Value = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
                break;
            case float or double:
                cell.Value = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                break;
            case Enum enumValue:
                cell.Value = enumValue.ToString();
                break;
            default:
                cell.Value = Convert.ToString(value, CultureInfo.CurrentCulture) ?? "";
                break;
        }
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
