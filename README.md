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

## Persist column visibility

Set `VisibilityStorageKey` on each grid instance to persist its selected columns in browser `localStorage`:

```razor
<GenericDataGrid TItem="Product"
                 Columns="_columns"
                 LoadData="LoadData"
                 VisibilityStorageKey="products-grid-columns"
                 Height="600px" />
```

Use a different key for each grid whose column selection should be stored independently. If the key is omitted or empty, column visibility is not persisted. An empty selection (all columns hidden) is also persisted correctly.

## Run
Open `GenericDataGrid.sln`, choose `GenericDataGrid.Demo` as startup project, then run.
Sample API: `/api/products`. Repository applies search, filters, sort and pagination server-side.

## API contract
The grid passes `GridRequest` containing:
- `PaginationRequestModel(Page, PageSize, SearchTerm)`
- `SortQuery(SortOrder, SortColumn)` with ascending `Acs`
- `List<FilterData>` containing `ColumnName`, `Type`, `Operation`, `Value`, `Value2`, `IsActive`

This rebuild was generated against the existing header/filter/pagination patterns and ProductSerialsWrapper markup found in the user's previous files. The archive is integrity-checked; a dotnet build was not run in this environment.
