using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using MudBlazor;
using System.Text.Json;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using GenericDataGrid.Core;
using GenericDataGrid.Models;

namespace GenericDataGrid.Components;

public partial class GenericDataGrid<TItem> : IAsyncDisposable
{
    private const string JavaScriptModulePath = "./_content/GenericDataGrid/genericDataGrid.js";
    private const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string IndexColumnName = "__gdg_index";

    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Parameter, EditorRequired] public IReadOnlyList<GridColumn<TItem>> Columns { get; set; } = [];
    [Parameter, EditorRequired] public Func<GridRequest, Task<GridResult<TItem>>> LoadData { get; set; } = default!;
    [Parameter] public EventCallback<TItem> RowClick { get; set; }
    [Parameter] public RenderFragment<TItem>? RowActions { get; set; }
    [Parameter] public EventCallback<HashSet<TItem>> SelectedItemsChanged { get; set; }
    [Parameter] public RenderFragment? ToolbarContent { get; set; }
    [Parameter] public bool Outlined { get; set; } = true;
    [Parameter] public bool Dense { get; set; } = true;
    [Parameter] public bool Hover { get; set; } = true;
    [Parameter] public bool Bordered { get; set; } = true;
    [Parameter] public bool Striped { get; set; } = true;
    [Parameter] public bool FixedHeader { get; set; } = true;
    [Parameter] public bool Compact { get; set; }
    [Parameter] public bool Virtualize { get; set; }
    [Parameter] public float ItemSize { get; set; }
    [Parameter] public int OverscanCount { get; set; } = 3;
    [Parameter] public string? ContainerClass { get; set; }
    [Parameter] public string? Height { get; set; }
    [Parameter] public int InitialPageSize { get; set; } = 10;
    [Parameter] public int[] PageSizes { get; set; } = [10, 20, 50, 100];
    [Parameter] public int ExportPageSize { get; set; } = 500;
    [Parameter] public GridOptions Options { get; set; } = new();
    [Parameter] public string? VisibilityStorageKey { get; set; }
    [Parameter] public string? SettingsStorageKey { get; set; }

    private List<TItem> _items = [];
    private TItem? _selectedItem;
    private bool _hasSelectedItem;
    private HashSet<TItem> _selectedItems = [];
    private List<GridColumn<TItem>> _orderedColumns = [];
    private IReadOnlyList<GridColumn<TItem>> _visibleOrderedColumns = [];
    private readonly Dictionary<object, int> _rowIndexes = [];
    private int _nullItemIndex = -1;
    private bool _loading;
    private bool _exporting;
    private bool _isFullscreen;
    private DateTimeOffset? _lastRefreshedAt;
    private int _totalCount;
    private int _totalPages = 1;
    private string? _error;
    private string? _exportError;
    private string _search = "";
    private string _sortColumn = "";
    private string _sortOrder = "";
    private readonly Dictionary<string, FilterData> _filters = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _columnSearches = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _visibleColumns = new(StringComparer.OrdinalIgnoreCase);
    private bool _visibilityInitialized;
    private GridRequest _request = new();
    private IJSObjectReference? _storageModule;
    private IJSObjectReference? _dragModule;
    private ElementReference _gridRoot;
    private DotNetObjectReference<GenericDataGrid<TItem>>? _dotNetReference;
    private readonly Dictionary<string, int> _columnWidths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ColumnStyleCacheEntry> _columnStyleCache = new(StringComparer.OrdinalIgnoreCase);

    private readonly record struct ColumnStyleCacheEntry(string? ConfiguredWidth, int? ResizedWidth, string Style);
    private string? _draggedHeaderColumn;
    private string? _dragOverHeaderColumn;
    private readonly SemaphoreSlim _loadDataLock = new(1, 1);
    private long _reloadVersion;

    private string GetColumnStyle(GridColumn<TItem> column)
    {
        int? resizedWidth = _columnWidths.TryGetValue(column.ColumnName, out var width)
            ? width
            : null;

        if (_columnStyleCache.TryGetValue(column.ColumnName, out var cached) &&
            cached.ConfiguredWidth == column.Width &&
            cached.ResizedWidth == resizedWidth)
        {
            return cached.Style;
        }

        var effectiveWidth = resizedWidth.HasValue
            ? resizedWidth.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px"
            : column.Width;
        var style = string.IsNullOrWhiteSpace(effectiveWidth)
            ? string.Empty
            : "width:" + effectiveWidth + ";min-width:" + effectiveWidth;

        _columnStyleCache[column.ColumnName] =
            new ColumnStyleCacheEntry(column.Width, resizedWidth, style);

        return style;
    }

    private int? _cachedIndexWidth;
    private string _cachedIndexStyle = "width:52px;min-width:52px";

    private string GetIndexColumnStyle()
    {
        int? width = _columnWidths.TryGetValue(IndexColumnName, out var configuredWidth)
            ? configuredWidth
            : null;

        if (_cachedIndexWidth == width)
            return _cachedIndexStyle;

        _cachedIndexWidth = width;
        _cachedIndexStyle = width.HasValue
            ? $"width:{width.Value}px;min-width:{width.Value}px"
            : "width:52px;min-width:52px";

        return _cachedIndexStyle;
    }

    private void RefreshVisibleColumns()
    {
        var visibleCount = 0;
        foreach (var column in _orderedColumns)
        {
            if (!column.Hideable || _visibleColumns.Contains(column.ColumnName))
                visibleCount++;
        }

        if (_visibleOrderedColumns.Count == visibleCount)
        {
            var currentIndex = 0;
            var unchanged = true;

            foreach (var column in _orderedColumns)
            {
                if (column.Hideable && !_visibleColumns.Contains(column.ColumnName))
                    continue;

                if (!ReferenceEquals(_visibleOrderedColumns[currentIndex], column))
                {
                    unchanged = false;
                    break;
                }

                currentIndex++;
            }

            if (unchanged)
                return;
        }

        var visibleColumns = new GridColumn<TItem>[visibleCount];
        var index = 0;
        foreach (var column in _orderedColumns)
        {
            if (!column.Hideable || _visibleColumns.Contains(column.ColumnName))
                visibleColumns[index++] = column;
        }

        _visibleOrderedColumns = visibleColumns;
    }

    private void RebuildRowIndexes()
    {
        _rowIndexes.Clear();
        _nullItemIndex = -1;

        for (var index = 0; index < _items.Count; index++)
        {
            var item = _items[index];
            if (item is null)
            {
                if (_nullItemIndex < 0)
                    _nullItemIndex = index;
                continue;
            }

            _rowIndexes.TryAdd(item, index);
        }
    }

    private int GetRowNumber(TItem item)
    {
        var index = item is null
            ? _nullItemIndex
            : _rowIndexes.TryGetValue(item, out var foundIndex) ? foundIndex : -1;

        return _request.Pagination.Page * _request.Pagination.PageSize
               - _request.Pagination.PageSize + index + 1;
    }

    [JSInvokable]
    public async Task SetColumnWidth(string columnName, int width)
    {
        var column = _orderedColumns.FirstOrDefault(c => c.ColumnName.Equals(columnName, StringComparison.OrdinalIgnoreCase));
        if (column is null || !column.Resizable) return;
        var min = Math.Max(40, column.MinWidth);
        var max = Math.Max(min, column.MaxWidth is > 0 ? column.MaxWidth.Value : int.MaxValue);
        _columnWidths[columnName] = Math.Clamp(width, min, max);
        await PersistSettingsAsync();
        await InvokeAsync(StateHasChanged);
    }

    [JSInvokable]
    public async Task SetColumnWidths(Dictionary<string, int> widths)
    {
        foreach (var (columnName, width) in widths)
        {
            if (columnName.Equals(IndexColumnName, StringComparison.OrdinalIgnoreCase))
            {
                _columnWidths[IndexColumnName] = Math.Clamp(width, 40, 72);
                continue;
            }

            var column = _orderedColumns.FirstOrDefault(c =>
                c.ColumnName.Equals(columnName, StringComparison.OrdinalIgnoreCase));
            if (column is null) continue;

            // Auto-fit is independent from manual resize capability.
            var min = column.Resizable ? Math.Max(40, column.MinWidth) : 40;
            var max = column.Resizable && column.MaxWidth is > 0 ? column.MaxWidth.Value : int.MaxValue;
            _columnWidths[columnName] = Math.Clamp(width, min, max);
        }

        await PersistSettingsAsync();
        await InvokeAsync(StateHasChanged);
    }

    private async Task AutoFitColumnsAsync()
    {
        if (!Options.EnableAutoFit || _dragModule is null) return;
        await _dragModule.InvokeVoidAsync("autoFitColumns", _gridRoot, _dotNetReference);
    }

    private async Task ToggleFullscreenAsync()
    {
        if (!Options.EnableFullscreen || _dragModule is null) return;
        await _dragModule.InvokeVoidAsync("toggleFullscreen", _gridRoot, _dotNetReference);
    }

    [JSInvokable]
    public Task OnFullscreenChanged(bool isFullscreen)
    {
        _isFullscreen = isFullscreen;
        return InvokeAsync(StateHasChanged);
    }

    private async Task QuickFilterAsync(GridColumn<TItem> column, TItem item)
    {
        if (_loading || !Options.EnableQuickFilter || !column.UseFilter)
            return;

        var valueSelector = column.FilterValueSelector ?? column.ValueSelector;
        if (valueSelector is null)
            return;

        var rawValue = valueSelector(item);
        if (rawValue is null)
            return;

        var operation = column.FilterType is FilterType.String or FilterType.EnumString
            ? FilterOperation.Contains
            : FilterOperation.Equals;
        var value = rawValue switch
        {
            DateTime dateTime => dateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            DateTimeOffset dateTimeOffset => dateTimeOffset.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
            _ => rawValue.ToString()
        };

        _filters[column.ColumnName] = new FilterData
        {
            ColumnName = column.ColumnName,
            Type = column.FilterType,
            Operation = operation,
            Value = value,
            IsActive = true
        };
        _request.Pagination = _request.Pagination with { Page = 1 };
        await ReloadAsync();
    }

    private string? EffectiveSettingsStorageKey =>
        !string.IsNullOrWhiteSpace(SettingsStorageKey) ? SettingsStorageKey : VisibilityStorageKey;

    private float EffectiveItemSize => ItemSize > 0 ? ItemSize : Compact ? 36f : Dense ? 40f : 48f;

    private string EffectiveSelectedRowColor =>
        string.IsNullOrWhiteSpace(Options.SelectedRowColor) ? "#E3F2FD" : Options.SelectedRowColor;

    private string? EffectiveSortDescription
    {
        get
        {
            if (string.IsNullOrWhiteSpace(_sortColumn) || string.IsNullOrWhiteSpace(_sortOrder))
                return null;

            var columnTitle = _orderedColumns.FirstOrDefault(
                column => string.Equals(column.ColumnName, _sortColumn, StringComparison.OrdinalIgnoreCase))?.Title
                ?? _sortColumn;

            var direction = _sortOrder.Equals("Acs", StringComparison.OrdinalIgnoreCase) ||
                            _sortOrder.Equals("Asc", StringComparison.OrdinalIgnoreCase)
                ? "صعودی"
                : _sortOrder.Equals("Desc", StringComparison.OrdinalIgnoreCase)
                    ? "نزولی"
                    : _sortOrder;

            return $"{columnTitle}: {direction}";
        }
    }

    private string GetRowClass(TItem item, int rowNumber)
    {
        var isSelected = Options.EnableMultiSelect
            ? _selectedItems.Contains(item)
            : _hasSelectedItem && EqualityComparer<TItem>.Default.Equals(_selectedItem!, item);

        return isSelected ? "gdg-selected-row cursor-pointer" : "cursor-pointer";
    }

    private sealed class GridUserSettings
    {
        public List<string>? VisibleColumns { get; set; }
        public List<string>? ColumnOrder { get; set; }
        public int? PageSize { get; set; }
        public Dictionary<string, int>? ColumnWidths { get; set; }
    }

    protected override void OnParametersSet()
    {
        if (!_visibilityInitialized)
        {
            _orderedColumns = Columns.ToList();
            _visibleColumns = Columns.Where(c => !c.Hideable || c.Visible).Select(c => c.ColumnName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            _visibilityInitialized = true;
            RefreshVisibleColumns();
        }

        if (_request.Pagination.PageSize <= 0)
            _request = new GridRequest { Pagination = new(1, InitialPageSize, "") };

        RefreshVisibleColumns();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;

        try
        {
            _dragModule = await JS.InvokeAsync<IJSObjectReference>("import", JavaScriptModulePath);
            _dotNetReference = DotNetObjectReference.Create(this);
            await _dragModule.InvokeVoidAsync("enableColumnDragDrop", _gridRoot);
            await _dragModule.InvokeVoidAsync("enableColumnResizing", _gridRoot, _dotNetReference);
            await _dragModule.InvokeVoidAsync("enableFullscreenListener", _gridRoot, _dotNetReference);
        }
        catch (InvalidOperationException)
        {
            // JS interop may be unavailable during prerendering.
        }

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

                        if (settings.PageSize is > 0)
                            _request.Pagination = _request.Pagination with { PageSize = settings.PageSize.Value };

                        if (settings.ColumnWidths is not null)
                        {
                            foreach (var (columnName, width) in settings.ColumnWidths)
                            {
                                if (columnName.Equals(IndexColumnName, StringComparison.OrdinalIgnoreCase))
                                {
                                    if (width > 0) _columnWidths[IndexColumnName] = Math.Clamp(width, 40, 72);
                                    continue;
                                }

                                var column = _orderedColumns.FirstOrDefault(c =>
                                    c.ColumnName.Equals(columnName, StringComparison.OrdinalIgnoreCase));
                                if (column is null || width <= 0) continue;

                                var min = column.Resizable ? Math.Max(40, column.MinWidth) : 40;
                                var max = column.Resizable && column.MaxWidth is > 0
                                    ? Math.Max(min, column.MaxWidth.Value)
                                    : int.MaxValue;
                                _columnWidths[column.ColumnName] = Math.Clamp(width, min, max);
                            }
                        }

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

        RefreshVisibleColumns();
    }

    private async Task ResetGridAsync()
    {
        if (_loading)
            return;

        // Restore the component's declared defaults, not the previously persisted user state.
        _orderedColumns = Columns.ToList();
        _visibleColumns = Columns
            .Where(column => !column.Hideable || column.Visible)
            .Select(column => column.ColumnName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        _visibilityInitialized = true;
        RefreshVisibleColumns();

        _columnWidths.Clear();
        _columnStyleCache.Clear();
        _cachedIndexWidth = null;
        _columnSearches.Clear();
        _filters.Clear();
        _search = string.Empty;
        _sortColumn = string.Empty;
        _sortOrder = string.Empty;
        _selectedItems.Clear();
        _selectedItem = default;
        _hasSelectedItem = false;
        _request = new GridRequest
        {
            Pagination = new(1, Math.Max(1, InitialPageSize), string.Empty)
        };
        _error = null;
        _exportError = null;

        if (!string.IsNullOrWhiteSpace(EffectiveSettingsStorageKey))
        {
            try
            {
                _storageModule ??= await JS.InvokeAsync<IJSObjectReference>("import", JavaScriptModulePath);
                await _storageModule.InvokeVoidAsync("removeItem", EffectiveSettingsStorageKey);
            }
            catch (JSException)
            {
                // The in-memory grid is still reset if browser storage is unavailable.
            }
            catch (InvalidOperationException)
            {
                // JS interop may be unavailable during prerendering.
            }
        }

        await InvokeAsync(StateHasChanged);
        await ReloadAsync();
    }

    private async Task PersistSettingsAsync()
    {
        if (string.IsNullOrWhiteSpace(EffectiveSettingsStorageKey) || _storageModule is null)
            return;

        var settings = new GridUserSettings
        {
            VisibleColumns = _visibleColumns.ToList(),
            ColumnOrder = _orderedColumns.Select(c => c.ColumnName).ToList(),
            PageSize = _request.Pagination.PageSize,
            ColumnWidths = new Dictionary<string, int>(_columnWidths, StringComparer.OrdinalIgnoreCase),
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

        RefreshVisibleColumns();
    }

    private async Task ColumnOrderChanged(List<string> order)
    {
        ApplyColumnOrder(order);
        await PersistSettingsAsync();
        await InvokeAsync(StateHasChanged);
    }

    private string GetHeaderClass(GridColumn<TItem> column)
    {
        var isDragging = _draggedHeaderColumn == column.ColumnName;
        var isDragOver = _dragOverHeaderColumn == column.ColumnName;

        return (isDragging, isDragOver) switch
        {
            (true, true) => "gdg-header-dragging gdg-header-drag-over",
            (true, false) => "gdg-header-dragging",
            (false, true) => "gdg-header-drag-over",
            _ => string.Empty
        };
    }

    private void StartHeaderDrag(GridColumn<TItem> column)
    {
        _draggedHeaderColumn = column.Reorderable ? column.ColumnName : null;
    }

    private void SetHeaderDragOver(GridColumn<TItem> column)
    {
        if (_draggedHeaderColumn is not null && column.Reorderable && _draggedHeaderColumn != column.ColumnName)
            _dragOverHeaderColumn = column.ColumnName;
    }

    private void ClearHeaderDragOver(GridColumn<TItem> column)
    {
        if (_dragOverHeaderColumn == column.ColumnName) _dragOverHeaderColumn = null;
    }

    private async Task DropHeaderColumnAsync(GridColumn<TItem> target)
    {
        var sourceName = _draggedHeaderColumn;
        EndHeaderDrag();
        if (sourceName is null || !target.Reorderable ||
            string.Equals(sourceName, target.ColumnName, StringComparison.OrdinalIgnoreCase))
            return;

        var movable = _orderedColumns.Where(c => c.Reorderable).Select(c => c.ColumnName).ToList();
        var sourceIndex = movable.FindIndex(x => x.Equals(sourceName, StringComparison.OrdinalIgnoreCase));
        var targetIndex = movable.FindIndex(x => x.Equals(target.ColumnName, StringComparison.OrdinalIgnoreCase));
        if (sourceIndex < 0 || targetIndex < 0) return;

        var moved = movable[sourceIndex];
        movable.RemoveAt(sourceIndex);
        movable.Insert(targetIndex, moved);
        var position = 0;
        var order = _orderedColumns.Select(c => c.Reorderable ? movable[position++] : c.ColumnName).ToList();
        await ColumnOrderChanged(order);
    }

    private void EndHeaderDrag()
    {
        _draggedHeaderColumn = null;
        _dragOverHeaderColumn = null;
    }

    private FilterData? GetFilter(string columnName) => _filters.TryGetValue(columnName, out var filter) ? filter : null;

    private string? GetColumnSearch(string columnName) =>
        _columnSearches.TryGetValue(columnName, out var search) ? search : null;

    private async Task ColumnSearchChanged((string ColumnName, string SearchTerm) search)
    {
        if (_loading)
            return;

        var column = Columns.FirstOrDefault(c =>
            c.Searchable && c.ColumnName.Equals(search.ColumnName, StringComparison.OrdinalIgnoreCase));
        if (column is null)
            return;

        if (string.IsNullOrWhiteSpace(search.SearchTerm))
            _columnSearches.Remove(search.ColumnName);
        else
            _columnSearches[search.ColumnName] = search.SearchTerm.Trim();

        _request.Pagination = _request.Pagination with { Page = 1 };
        await ReloadAsync();
    }

    /// <summary>
    /// Reloads the current page while preserving the current search, filters, and sorting.
    /// </summary>
    public Task RefreshAsync() => ReloadAsync();

    /// <summary>
    /// Navigates to the requested page and reloads its data.
    /// The page is clamped to the available range after the first successful load.
    /// </summary>
    public async Task GoToPageAsync(int page)
    {
        if (_loading)
            return;

        var targetPage = Math.Max(1, page);

        if (_lastRefreshedAt.HasValue)
            targetPage = Math.Min(targetPage, _totalPages);

        _request.Pagination = _request.Pagination with { Page = targetPage };
        await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        if (_loading)
            return;

        var reloadVersion = Interlocked.Increment(ref _reloadVersion);
        _loading = true;
        _error = null;

        var request = new GridRequest
        {
            Pagination = new(_request.Pagination.Page, _request.Pagination.PageSize, _search),
            Sort = new(_sortOrder, _sortColumn),
            Filters = _filters.Values.Where(f => f.IsActive).ToList(),
            ColumnSearches = new(_columnSearches, StringComparer.OrdinalIgnoreCase)
        };

        _request = request;
        await InvokeAsync(StateHasChanged);

        try
        {
            var result = await LoadDataSafelyAsync(request);

            // A newer reload superseded this one while its data request was running.
            if (reloadVersion != Volatile.Read(ref _reloadVersion))
                return;

            _lastRefreshedAt = DateTimeOffset.Now;
            _items = result.Items.ToList();
            RebuildRowIndexes();
            _totalCount = result.TotalCount;
            _totalPages = Math.Max(1, result.TotalPages);
            if (result.Page > 0) _request.Pagination = _request.Pagination with { Page = result.Page };
        }
        catch (Exception ex)
        {
            if (reloadVersion == Volatile.Read(ref _reloadVersion))
                _error = ex.Message;
        }
        finally
        {
            if (reloadVersion == Volatile.Read(ref _reloadVersion))
            {
                _loading = false;
                await InvokeAsync(StateHasChanged);
            }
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
        if (_loading)
            return;

        _search = value ?? "";
        _request.Pagination = _request.Pagination with { Page = 1 };
        await ReloadAsync();
    }

    private async Task SearchKeyUp(KeyboardEventArgs args)
    {
        if (!_loading && args.Key == "Enter")
        {
            _request.Pagination = _request.Pagination with { Page = 1 };
            await ReloadAsync();
            }
    }

    private async Task ClearSearchAsync()
    {
        if (_loading || string.IsNullOrEmpty(_search))
            return;

        _search = string.Empty;
        _request.Pagination = _request.Pagination with { Page = 1 };
        await ReloadAsync();
    }

    private async Task PageChanged(int page)
    {
        if (_loading)
            return;

        _request.Pagination = _request.Pagination with { Page = Math.Max(1, page) };
        await ReloadAsync();
    }

    private async Task PageSizeChanged(int pageSize)
    {
        if (_loading)
            return;

        _request.Pagination = _request.Pagination with { Page = 1, PageSize = pageSize };
        await ReloadAsync();
        await PersistSettingsAsync();
    }

    private async Task SortChanged((string SortOrder, string ColumnName) sortData)
    {
        if (_loading)
            return;

        _sortOrder = sortData.SortOrder;
        _sortColumn = sortData.ColumnName;
        _request.Pagination = _request.Pagination with { Page = 1 };
        await ReloadAsync();
    }

    private async Task ClearSortAsync()
    {
        if (_loading)
            return;

        _sortOrder = string.Empty;
        _sortColumn = string.Empty;
        _request.Pagination = _request.Pagination with { Page = 1 };
        await ReloadAsync();
    }

    private async Task FilterChanged(FilterData filter)
    {
        if (_loading)
            return;

        if (filter.IsActive) _filters[filter.ColumnName] = filter;
        else _filters.Remove(filter.ColumnName);
        _request.Pagination = _request.Pagination with { Page = 1 };
        await ReloadAsync();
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
        RefreshVisibleColumns();

        await PersistSettingsAsync();
        await InvokeAsync(StateHasChanged);
    }

    private async Task ExportExcelAsync()
    {
        if (!Options.EnableExcelExport || _exporting) return;

        _exporting = true;
        _exportError = null;
        await InvokeAsync(StateHasChanged);

        string? tempFilePath = null;
        try
        {
            var exportColumns = _orderedColumns
                .Where(c => !c.Hideable || _visibleColumns.Contains(c.ColumnName))
                .ToList();

            if (exportColumns.Count == 0)
                throw new InvalidOperationException("ستونی برای خروجی انتخاب نشده است.");

            var pageSize = Math.Clamp(ExportPageSize, 1, 5000);
            var searchSnapshot = _search;
            var sortColumnSnapshot = _sortColumn;
            var sortOrderSnapshot = _sortOrder;
            var columnSearchesSnapshot = new Dictionary<string, string>(_columnSearches, StringComparer.OrdinalIgnoreCase);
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
                1, pageSize, searchSnapshot, sortColumnSnapshot, sortOrderSnapshot, filtersSnapshot, columnSearchesSnapshot));

            const int excelMaxRows = 1_048_576;
            var totalRows = Math.Min((long)firstResult.TotalCount, excelMaxRows - 1L);
            var totalPages = (int)Math.Ceiling((decimal)(totalRows / pageSize));

            tempFilePath = Path.Combine(Path.GetTempPath(), $"GenericDataGrid_{Guid.NewGuid():N}.xlsx");
            await using (var fileStream = new FileStream(
                tempFilePath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
                bufferSize: 64 * 1024, options: FileOptions.SequentialScan))
            using (var document = SpreadsheetDocument.Create(fileStream, SpreadsheetDocumentType.Workbook))
            {
                var workbookPart = document.AddWorkbookPart();
                workbookPart.Workbook = new Workbook();
                var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();

                using (var writer = OpenXmlWriter.Create(worksheetPart))
                {
                    writer.WriteStartElement(new Worksheet());
                    writer.WriteStartElement(new SheetData());

                    WriteExcelRow(writer, 1, exportColumns.Select(c => (object?)c.Title));

                    var nextRow = 2;
                    var writtenRows = WriteExcelRows(writer, nextRow, exportColumns, firstResult.Items, totalRows);
                    nextRow += writtenRows;

                    for (var page = 2; page <= totalPages && nextRow <= excelMaxRows; page++)
                    {
                        var result = await LoadDataSafelyAsync(CreateExportRequest(
                            page, pageSize, searchSnapshot, sortColumnSnapshot, sortOrderSnapshot, filtersSnapshot, columnSearchesSnapshot));

                        writtenRows = WriteExcelRows(writer, nextRow, exportColumns, result.Items, totalRows - (nextRow - 2));
                        nextRow += writtenRows;
                        if (writtenRows == 0) break;
                    }

                    writer.WriteEndElement(); // SheetData
                    writer.WriteEndElement(); // Worksheet
                }

                var sheets = workbookPart.Workbook.AppendChild(new Sheets());
                sheets.Append(new Sheet
                {
                    Id = workbookPart.GetIdOfPart(worksheetPart),
                    SheetId = 1,
                    Name = "Data"
                });
                workbookPart.Workbook.Save();
            }

            _storageModule ??= await JS.InvokeAsync<IJSObjectReference>("import", JavaScriptModulePath);
            await using var downloadStream = new FileStream(
                tempFilePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                bufferSize: 64 * 1024, options: FileOptions.Asynchronous | FileOptions.SequentialScan);
            using var streamReference = new DotNetStreamReference(downloadStream);
            var fileName = $"GenericDataGrid_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx";
            await _storageModule.InvokeVoidAsync("downloadStream", fileName, ExcelContentType, streamReference);
        }
        catch (Exception ex)
        {
            _exportError = $"تهیه فایل Excel ناموفق بود: {ex.Message}";
        }
        finally
        {
            if (tempFilePath is not null)
            {
                try { File.Delete(tempFilePath); }
                catch { /* Temporary file cleanup is best-effort. */ }
            }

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
        List<FilterData> filters,
        Dictionary<string, string> columnSearches) => new()
    {
        Pagination = new(page, pageSize, search),
        Sort = new(sortOrder, sortColumn),
        Filters = filters,
        ColumnSearches = columnSearches
    };

    private static int WriteExcelRows(
        OpenXmlWriter writer,
        int firstRow,
        IReadOnlyList<GridColumn<TItem>> columns,
        IEnumerable<TItem> items,
        long remainingRows)
    {
        var rowNumber = firstRow;
        var written = 0;
        foreach (var item in items)
        {
            if (written >= remainingRows || rowNumber > 1_048_576)
                break;

            WriteExcelRow(writer, rowNumber, columns.Select(c => c.ValueSelector?.Invoke(item)));
            rowNumber++;
            written++;
        }

        return written;
    }

    private static void WriteExcelRow(OpenXmlWriter writer, int rowIndex, IEnumerable<object?> values)
    {
        writer.WriteStartElement(new Row { RowIndex = (uint)rowIndex });

        var columnIndex = 0;
        foreach (var value in values)
        {
            columnIndex++;
            var cell = new Cell { CellReference = $"{GetExcelColumnName(columnIndex)}{rowIndex}" };

            switch (value)
            {
                case null:
                    cell.DataType = CellValues.InlineString;
                    writer.WriteStartElement(cell);
                    writer.WriteElement(new InlineString(new Text(string.Empty)));
                    writer.WriteEndElement();
                    break;
                case bool boolean:
                    cell.DataType = CellValues.Boolean;
                    cell.CellValue = new CellValue(boolean ? "1" : "0");
                    writer.WriteElement(cell);
                    break;
                case byte or sbyte or short or ushort or int or uint or long or ulong or decimal or float or double:
                    cell.DataType = CellValues.Number;
                    cell.CellValue = new CellValue(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture));
                    writer.WriteElement(cell);
                    break;
                case DateTime dateTime:
                    WriteInlineStringCell(writer, cell, dateTime.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture));
                    break;
                case DateTimeOffset dateTimeOffset:
                    WriteInlineStringCell(writer, cell, dateTimeOffset.ToString("yyyy-MM-dd HH:mm:ss zzz", System.Globalization.CultureInfo.InvariantCulture));
                    break;
                case Enum enumValue:
                    WriteInlineStringCell(writer, cell, enumValue.ToString());
                    break;
                default:
                    WriteInlineStringCell(writer, cell, Convert.ToString(value, System.Globalization.CultureInfo.CurrentCulture) ?? "");
                    break;
            }
        }

        writer.WriteEndElement();
    }

    private static void WriteInlineStringCell(OpenXmlWriter writer, Cell cell, string value)
    {
        cell.DataType = CellValues.InlineString;
        writer.WriteStartElement(cell);
        writer.WriteElement(new InlineString(new Text(value) { Space = SpaceProcessingModeValues.Preserve }));
        writer.WriteEndElement();
    }

    private static string GetExcelColumnName(int columnNumber)
    {
        var name = string.Empty;
        while (columnNumber > 0)
        {
            var remainder = (columnNumber - 1) % 26;
            name = (char)('A' + remainder) + name;
            columnNumber = (columnNumber - 1) / 26;
        }
        return name;
    }

    public async ValueTask DisposeAsync()
    {
        if (_dragModule is not null)
        {
            try
            {
                await _dragModule.InvokeVoidAsync("disableColumnDragDrop", _gridRoot);
                await _dragModule.InvokeVoidAsync("disableColumnResizing", _gridRoot);
                await _dragModule.InvokeVoidAsync("disableFullscreenListener", _gridRoot);
                await _dragModule.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
                // The Blazor Server circuit may already be disconnected.
            }
        }

        _dotNetReference?.Dispose();

        if (_storageModule is not null)
        {
            try
            {
                await _storageModule.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
                // The Blazor Server circuit may already be disconnected.
            }
        }
    }

    private async Task HandleRowClick(TableRowClickEventArgs<TItem> args)
    {
        if (!Options.EnableMultiSelect)
        {
            _selectedItem = args.Item;
            _hasSelectedItem = true;
        }

        await RowClick.InvokeAsync(args.Item);
    }

    private async Task HandleSelectedItemsChanged(HashSet<TItem> selectedItems)
    {
        _selectedItems = selectedItems;
        await SelectedItemsChanged.InvokeAsync(_selectedItems);
    }
}