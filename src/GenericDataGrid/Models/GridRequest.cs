namespace GenericDataGrid.Models;

public sealed class GridRequest
{
    public PaginationRequestModel Pagination { get; set; } = new(1, 10, "");
    public SortQuery Sort { get; set; } = new("", "");
    public List<FilterData> Filters { get; set; } = [];
}
