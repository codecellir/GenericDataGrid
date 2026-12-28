namespace GenericDataGrid.Models;

/// <summary>
/// Optional features and visual settings for the generic data grid.
/// </summary>
public sealed class GridOptions
{
    /// <summary>
    /// Shows the Excel export action in the grid toolbar.
    /// Disabled by default.
    /// </summary>
    public bool EnableExcelExport { get; set; }

    /// <summary>
    /// Enables selecting multiple rows using the table selection checkboxes.
    /// Disabled by default.
    /// </summary>
    public bool EnableMultiSelect { get; set; }

    /// <summary>
    /// Background color applied to the currently selected row.
    /// Accepts any valid CSS color value. Defaults to a light blue.
    /// </summary>
    public string SelectedRowColor { get; set; } = "#E3F2FD";

    /// <summary>Shows the Auto Fit Columns action in the toolbar.</summary>
    public bool EnableAutoFit { get; set; } = true;
}