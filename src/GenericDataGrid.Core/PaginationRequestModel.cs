namespace GenericDataGrid.Core;

public sealed record PaginationRequestModel(int Page, int PageSize, string SearchTerm);
