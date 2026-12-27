# GenericDataGrid Rebuild — .NET 10 / MudBlazor 8.15

This solution contains a reusable Razor Class Library and a real Blazor Server sample that uses it.

## Column header behavior
Each column header contains:
- Sort button (ascending legacy value `Acs`, descending `Desc`)
- Filter popup in that same column header
- Filter type selector logic for String/Numeric/Enum/Boolean and operations
- Apply/Clear callbacks that reload the data

## Grid features
- Server-side loading through `Func<GridRequest, Task<GridResult<TItem>>>`
- Search on Enter
- Column-level filters stored in a `FilterData` list
- Sorting and server pagination
- Page size selector and refresh
- Column visibility picker with select-all, always-visible columns, column reordering and anchored columns
- Generic row templates and custom value selectors
- Row click callback
- Optional fixed grid height with a vertically scrollable body and sticky header
- Optional `Compact` mode for reduced row height, cell padding and typography
- Optional MudTable virtualization with configurable row size and overscan
- Full grid-state persistence (columns, order, search, filters, sorting, page and page size)
- Excel export of all server-side pages matching the current search, filters and sort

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

The column picker includes a select-all option and compact move-up/move-down controls. `Visible` controls the initial visibility; users can subsequently show or hide any hideable column.\n\nSet `Reorderable = false` to anchor a column in its original position. Anchored columns cannot be moved; other columns can be reordered around them while the anchored column keeps its exact slot. This is independent of `Hideable`, so a column can be anchored and still be hideable (or vice versa). Column order is persisted alongside visibility when `VisibilityStorageKey` is configured, using the `:order` suffix.

## Persist complete grid settings

Set `SettingsStorageKey` to persist the grid's complete user state in browser `localStorage`:

- Visible columns and column order
- Search text
- Active column filters
- Sort column and direction
- Current page and page size

```razor
<GenericDataGrid TItem="Product"
                 Columns="_columns"
                 LoadData="LoadData"
                 SettingsStorageKey="products-grid-settings"
                 Height="600px" />
```

Use a different key for each independent grid instance. The existing `VisibilityStorageKey` parameter remains supported as a backward-compatible fallback. Existing stored visibility arrays and the previous visibility/order JSON object can still be restored. An empty visible-column selection is preserved. Settings are stored only when one of these keys is provided.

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

The toolbar's Excel button exports every page matching the current search, active filters and sort order. It exports the currently visible columns in their displayed order. The component requests data in batches using `ExportPageSize` (default 100), so the export is not limited to the currently displayed page.

For columns rendered with a custom `Template`, also provide `ValueSelector` if that column should contain a value in Excel:

```csharp
new GridColumn<Product>
{
    ColumnName = "Active",
    Title = "فعال",
    Template = product => @<BooleanStatusIcon Value="@product.Active" />,
    ValueSelector = product => product.Active
};
```

The export is generated with ClosedXML. The consuming application's `LoadData` implementation must honor the page, search, filters and sort fields in `GridRequest` for all exported pages.

## Run
Open `GenericDataGrid.sln`, choose `GenericDataGrid.Demo` as startup project, then run.
Sample API: `/api/products`. Repository applies search, filters, sort and pagination server-side.

## API contract
The grid passes `GridRequest` containing:
- `PaginationRequestModel(Page, PageSize, SearchTerm)`
- `SortQuery(SortOrder, SortColumn)` with ascending `Acs`
- `List<FilterData>` containing `ColumnName`, `Type`, `Operation`, `Value`, `Value2`, `IsActive`

This rebuild was generated against the existing header/filter/pagination patterns and ProductSerialsWrapper markup found in the user's previous files. The archive is integrity-checked; a dotnet build was not run in this environment.
