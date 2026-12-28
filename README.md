# GenericDataGrid — .NET 11 / MudBlazor 9.17

This solution contains a reusable Razor Class Library and a real Blazor Server sample that uses it.

## Column header behavior
Each column header contains:
- Sort button (ascending legacy value `Acs`, descending `Desc`)
- Filter popup in that same column header
- Filter type selector logic for String/Numeric/Enum/Boolean and operations
- Apply/Clear callbacks that reload the data

For example, a formatted price column can keep its display formatting while filtering on the numeric value:

```csharp
new GridColumn<Product>
{
    ColumnName = "Price",
    Title = "قیمت",
    FilterType = FilterType.Numeric,
    ValueSelector = product => $"{product.Price:N0} IRR",
    FilterValueSelector = product => product.Price
};
```

## Column-level search

Enable `Searchable` on a column (it is enabled by default) to show a search control in its header. Search behavior follows the column's `FilterType`:

- `String`, `Numeric`, `DateTime`, and `EnumString`: text input.
- `Boolean`: selector with «همه»، «بلی» and «خیر» options. The request sends an empty value, `true`, or `false`.
- `Enum`: selector populated from `EnumType`. Labels use `DisplayAttribute.Name` when available; the search request sends the enum member name, not its translated label.

The selected search value is sent through `GridRequest.ColumnSearches`. Apply/Clear reloads the grid. Search terms are temporary and are not saved to browser storage. The consuming server query is responsible for interpreting each column's search value. The demo repository matches enum member names and their `DisplayAttribute` labels.

```csharp
new GridColumn<Product>
{
    ColumnName = "Active",
    Title = "فعال",
    FilterType = FilterType.Boolean,
    Searchable = true
};

new GridColumn<Product>
{
    ColumnName = "Status",
    Title = "وضعیت",
    FilterType = FilterType.Enum,
    EnumType = typeof(ProductStatus),
    Searchable = true
};
```

## Grid features
- Server-side loading through `Func<GridRequest, Task<GridResult<TItem>>>`
- Search on Enter with a one-click clear action
- Column-level filters stored in a `FilterData` list
- Sorting with a visible active column/direction indicator
- Server pagination with configurable page-size choices and a manual refresh action
- Visible record range and total count in the pagination footer
- Selected-row count in the toolbar when multi-select is enabled
- Column visibility picker with select-all, always-visible columns, column reordering and anchored columns
- Generic row templates and custom value selectors
- Row click callback with selected-row highlighting and configurable background color
- Optional multi-row selection with selection checkboxes and a selected-items callback

## Quick filter, fullscreen and refresh indicator

These toolbar and cell actions are enabled by default and can be disabled independently through `GridOptions`:

- **Quick Filter:** shows a subtle filter action beside filterable cell values. String and EnumString values use `Contains`; other filter types use `Equals`. The value comes from `FilterValueSelector` when provided, otherwise from `ValueSelector`. Use `FilterValueSelector` for formatted numeric values or translated enum labels so the server receives the underlying raw value. Applying a quick filter replaces the active filter for that column and returns to page 1.
- **Fullscreen:** expands the grid host to the browser fullscreen area. The toolbar icon reflects the current state, including when the user exits with Escape.
- **Refresh Indicator:** displays the local time of the last successful data load. Failed requests do not update the timestamp. The existing pagination refresh action remains available.

```razor
<GenericDataGrid TItem="Product"
                 Columns="_columns"
                 LoadData="LoadData"
                 Options="@(new GridOptions {
                     EnableQuickFilter = true,
                     EnableFullscreen = true,
                     EnableRefreshIndicator = true
                 })" />
```

## Selected row color

## Multi-select

Multi-select is disabled by default. Enable it with `GridOptions.EnableMultiSelect`. MudTable displays a selection checkbox for each row and allows selecting multiple rows; the selected-row background uses `SelectedRowColor`.

```razor
<GenericDataGrid TItem="Product"
                 Columns="_columns"
                 LoadData="LoadData"
                 Options="@(new GridOptions { EnableMultiSelect = true, SelectedRowColor = "#E3F2FD" })"
                 SelectedItemsChanged="OnSelectedItemsChanged" />
```

```csharp
private HashSet<Product> _selectedProducts = [];

private Task OnSelectedItemsChanged(HashSet<Product> selectedItems)
{
    _selectedProducts = selectedItems;
    return Task.CompletedTask;
}
```

When `EnableMultiSelect` is `false`, the existing single-row selection behavior remains active. `RowClick` continues to fire for row clicks in either mode; `SelectedItemsChanged` reports the multi-selection set.


Clicking a row marks it as selected. The default selected-row background is light blue (`#E3F2FD`). Override it through `GridOptions.SelectedRowColor` with any valid CSS color value:

```razor
<GenericDataGrid TItem="Product"
                 Columns="_columns"
                 LoadData="LoadData"
                 Options="@(new GridOptions { SelectedRowColor = "#FFF3CD" })" />
```

The selected-row color is a component configuration value; it is not included in the persisted user grid settings. Selecting another row moves the highlight to that row.

- Optional fixed grid height with a vertically scrollable body and sticky header
- Optional `Compact` mode for reduced row height, cell padding and typography
- Optional MudTable virtualization with configurable row size and overscan
- Optional persistence of column visibility, column order and page size
- Optional Excel export (disabled by default), enabled through GridOptions
- One-click quick filters on filterable cell values (`EnableQuickFilter`)
- Browser fullscreen mode with Escape-key support (`EnableFullscreen`)
- Last successful data-load time in the toolbar (`EnableRefreshIndicator`)

## Column-level search

Each searchable column has its own search control in the column header. Set `Searchable = false` to disable it for a specific column. The grid sends active searches through `GridRequest.ColumnSearches` as a dictionary keyed by `ColumnName`; these searches exist only for the current component session and are not persisted.

The search control adapts to the column type:

- `FilterType.Boolean`: a selector with **همه / بلی / خیر**. The values sent to the server are `true` and `false`.
- `FilterType.Enum`: a selector populated from `EnumType`. Labels use `DisplayAttribute` when available, while the submitted values are the enum member names (for example, `Available`). The server can match either the member name or its display label.
- `FilterType.EnumString`: remains a text search because it represents string values rather than a CLR enum.
- Other types: a text input; the server decides how to interpret the entered term.

Example:

```csharp
new GridColumn<Product>
{
    ColumnName = "Active",
    Title = "فعال",
    FilterType = FilterType.Boolean,
    Searchable = true
};

new GridColumn<Product>
{
    ColumnName = "Status",
    Title = "وضعیت کالا",
    FilterType = FilterType.Enum,
    EnumType = typeof(ProductStatus),
    Searchable = true
};
```

## DateTime column filters

Set a column's `FilterType` to `DateTime` to display Persian-calendar date pickers in its filter menu. The filter supports equality, before/after comparisons, and an inclusive date range with the `Between` operation. For a range, select both the start and end dates.

The component sends dates in the culture-independent `yyyy-MM-dd` format through `FilterData.Value` and `FilterData.Value2`; the consuming server query should parse that format and apply the requested operation. The demo includes a `CreatedAt` column and demonstrates server-side date filtering.

```csharp
new GridColumn<Product>
{
    ColumnName = "CreatedAt",
    Title = "تاریخ ثبت",
    FilterType = FilterType.DateTime,
    ValueSelector = product => product.CreatedAt
};
```

## Enum filters with DisplayAttribute

For enum columns, set `FilterType.Enum` and provide the enum CLR type through `EnumType`. The filter dropdown displays each member's `DisplayAttribute.Name` (or its enum member name when no Display attribute exists). The selected filter value sent in `FilterData.Value` remains the enum member name, so the server-side query should filter by that underlying name/value rather than the translated label.

```csharp
public enum ProductStatus
{
    [Display(Name = "موجود")]
    Available,

    [Display(Name = "ناموجود")]
    OutOfStock
}

new GridColumn<Product>
{
    ColumnName = "Status",
    Title = "وضعیت کالا",
    FilterType = FilterType.Enum,
    EnumType = typeof(ProductStatus),
    ValueSelector = product => product.Status
};
```

## Column visibility options

Columns are hideable by default. Set `Hideable = false` for a column that users must not be able to hide; it remains visible even if old visibility settings in localStorage do not include it.

```csharp
new GridColumn<Product>
{
    ColumnName = "Id",
    Title = "شناسه",
    Hideable = false,
    FilterType = FilterType.Numeric,
    ValueSelector = product => product.Id
};
```

The column picker includes a select-all option and compact move-up/move-down controls. `Visible` controls the initial visibility; users can subsequently show or hide any hideable column.

Set `Reorderable = false` to anchor a column in its original position. Anchored columns cannot be moved; other columns can be reordered around them while the anchored column keeps its exact slot. This is independent of `Hideable`, so a column can be anchored and still be hideable (or vice versa). Column order is persisted together with column visibility.

## Persist column layout preferences

Set `SettingsStorageKey` to persist only the user's grid layout preferences in browser `localStorage`:

- Visible/hidden columns
- Column order
- Page size

The current page, global search, column searches, active filters, and sort column/direction are temporary. The grid always starts on page 1. Page size is restored from localStorage when available; otherwise, `InitialPageSize` is used.

```razor
<GenericDataGrid TItem="Product"
                 Columns="_columns"
                 LoadData="LoadData"
                 SettingsStorageKey="products-grid-settings"
                 Height="600px" />
```

Use a different key for each independent grid instance. The existing `VisibilityStorageKey` parameter remains supported as a backward-compatible fallback. Existing stored visibility arrays and the previous visibility/order JSON object can still be restored. An empty visible-column selection is preserved. Settings are stored only when one of these keys is provided.

## Pagination and toolbar

The grid includes a page-size selector (10, 20, 50 and 100 by default), a manual refresh button, and a visible record range. Customize the available page sizes through `PageSizes`:

```razor
<GenericDataGrid TItem="Product"
                 Columns="_columns"
                 LoadData="LoadData"
                 InitialPageSize="20"
                 PageSizes="@(new[] { 20, 50, 100, 200 })"
                 Options="@(new GridOptions { EnableMultiSelect = true })" />
```

When multi-select is enabled, the toolbar displays the selected-row count. The search field shows a clear button whenever it contains text. The active sort column and direction are also shown in the toolbar.

## Virtualization

Enable virtualization when the grid has a fixed `Height` and each loaded page contains enough rows to benefit from rendering only visible rows:

```razor
<GenericDataGrid TItem="Product"
                 Columns="_columns"
                 LoadData="LoadData"
                 Height="600px"
                 Virtualize="true"
                 ItemSize="50"
                 OverscanCount="3"
                 InitialPageSize="100" />
```

Virtualization uses MudTable's built-in `Virtualize`, `ItemSize` and `OverscanCount` parameters. It virtualizes the items already returned by `LoadData`; it does not fetch additional server pages while scrolling. Server-side pagination remains responsible for retrieving data. If `ItemSize` is omitted or non-positive, the component uses 36px in Compact mode and 50px otherwise.

## Excel export

Excel export is disabled by default. Enable it explicitly through the Options parameter:

```razor
<GenericDataGrid TItem="Product"
                 Columns="_columns"
                 LoadData="LoadData"
                 Options="@(new GridOptions { EnableExcelExport = true })"
                 ExportPageSize="500" />
```

The toolbar button exports all server-side pages matching the current search, active filters and sort order. It exports visible columns in their current order. ExportPageSize controls the batch size (default 500; maximum 5000).

For columns rendered with a custom Template, also provide ValueSelector if that column should contain a value in Excel:

```csharp
new GridColumn<Product>
{
    ColumnName = "Active",
    Title = "فعال",
    Template = product => @<BooleanStatusIcon Value="@product.Active" />,
    ValueSelector = product => product.Active
};
```

The export uses the Open XML SDK and writes worksheet rows incrementally to a temporary file. Only one data batch is held at a time; it avoids keeping a complete ClosedXML workbook in server memory and avoids Base64 expansion during transfer. The browser still needs memory for the downloaded file. Excel's worksheet row limit is respected (1,048,576 rows including the header). Dates are exported as readable text; numeric and boolean values retain their Excel data types.

The consuming application's LoadData implementation must honor page, search, filters and sort fields in GridRequest for every requested batch. For very large exports, use a stable sort (include a unique tie-breaker in the server query) so records do not move between batches while the export is running.
## Run
Open `GenericDataGrid.sln`, choose `GenericDataGrid.Demo` as startup project, then run.
Sample API: `/api/products`. Repository applies search, filters, sort and pagination server-side.

## API contract
The grid passes `GridRequest` containing:
- `PaginationRequestModel(Page, PageSize, SearchTerm)`
- `SortQuery(SortOrder, SortColumn)` with ascending `Acs`
- `List<FilterData>` containing `ColumnName`, `Type`, `Operation`, `Value`, `Value2`, `IsActive`
- `Dictionary<string, string> ColumnSearches` mapping each currently searched column name to its search term (empty values remove that column's search)

A `dotnet build` has not been run for this revision.

## Column resizing, auto fit and row actions

Column resizing supports `MinWidth` and optional `MaxWidth`; `Width` supplies the initial CSS width. Auto Fit is available from the grid toolbar and can be disabled with `GridOptions.EnableAutoFit = false`.

```csharp
new GridColumn<Product>
{
    ColumnName = "Status",
    Title = "وضعیت",
    Width = "160px",
    MinWidth = 120,
    MaxWidth = 280
};
```

Provide a typed `RowActions` template to render per-row buttons or menus. The action cell is added only when the template is supplied; clicks inside it do not trigger the grid's `RowClick` callback.

```razor
<GenericDataGrid TItem="Product" Columns="_columns" LoadData="LoadData">
    <RowActions Context="product">
        <MudIconButton Icon="@Icons.Material.Filled.Visibility"
                       OnClick="@(() => OpenProduct(product))" />
    </RowActions>
</GenericDataGrid>
```

Column widths changed by the user, including Auto Fit results, are persisted with the other layout settings when `SettingsStorageKey` (or the backward-compatible `VisibilityStorageKey`) is provided.