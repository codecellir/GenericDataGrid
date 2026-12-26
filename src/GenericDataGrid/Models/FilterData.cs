namespace GenericDataGrid.Models;

/// <summary>Column filter contract, compatible in shape with the existing grid filter model.</summary>
public sealed class FilterData
{
    public string ColumnName { get; set; } = "";
    public FilterType Type { get; set; } = FilterType.String;
    public FilterOperation Operation { get; set; } = FilterOperation.Contains;
    public string? Value { get; set; }
    public string? Value2 { get; set; }
    public bool IsActive { get; set; } = true;
}
