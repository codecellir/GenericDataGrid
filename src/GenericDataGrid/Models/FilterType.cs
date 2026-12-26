namespace GenericDataGrid.Models;

public enum FilterType
{
    String,
    Numeric,
    Enum,
    EnumString,
    DateTime,
    Boolean
}

public enum FilterOperation
{
    Contains,
    Equals,
    NotEquals,
    GreaterThan,
    GreaterThanOrEqual,
    LessThan,
    LessThanOrEqual,
    StartsWith,
    EndsWith,
    Between
}
