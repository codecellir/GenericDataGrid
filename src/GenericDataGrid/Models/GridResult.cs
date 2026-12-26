namespace GenericDataGrid.Models;

public sealed class GridResult<TItem>
{
    public IReadOnlyList<TItem> Items { get; init; } = [];
    public int TotalCount { get; init; }
    public int TotalPages { get; init; }
    public int Page { get; init; } = 1;
}
