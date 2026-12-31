using Microsoft.AspNetCore.Components;

namespace GenericDataGrid.Components;

public partial class PaginationComponent
{
    [Parameter] public int Selected { get; set; } = 1;
    [Parameter] public EventCallback<int> SelectedChanged { get; set; }
    [Parameter] public int TotalPage { get; set; }
    [Parameter] public int TotalCount { get; set; }
    [Parameter] public int PageSize { get; set; } = 10;
    [Parameter] public EventCallback<int> PageSizeChanged { get; set; }
    [Parameter] public EventCallback OnRefresh { get; set; }
    [Parameter] public int[] PageSizes { get; set; } = [10, 20, 50, 100];
    [Parameter] public bool Loading { get; set; }

    private int StartRecord => TotalCount == 0 ? 0 : (Math.Max(1, Selected) - 1) * PageSize + 1;
    private int EndRecord => Math.Min(Math.Max(0, TotalCount), Math.Max(1, Selected) * PageSize);
}
