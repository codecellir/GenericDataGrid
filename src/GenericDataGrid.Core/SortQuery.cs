namespace GenericDataGrid.Core;

/// <summary>Sort order uses the legacy "Acs" value for ascending.</summary>
public sealed record SortQuery(string SortOrder, string SortColumn);
