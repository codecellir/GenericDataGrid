namespace GenericDataGrid.Models;

public sealed record PaginationRequestModel(int Page, int PageSize, string SearchTerm);
