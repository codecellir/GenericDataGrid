using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using MudBlazor;
using GenericDataGrid.Core;

namespace GenericDataGrid.Components;

public partial class SortableGridHeader
{
    private const string DateFilterFormat = "yyyy-MM-dd";
    private static readonly CultureInfo PersianCulture = GetPersianCulture();
    private static readonly ConcurrentDictionary<Type, IReadOnlyList<EnumOption>> EnumOptionsCache = new();
    private static readonly FilterOperation[] TextOperations =
    [
        FilterOperation.Contains,
        FilterOperation.Equals,
        FilterOperation.NotEquals,
        FilterOperation.StartsWith,
        FilterOperation.EndsWith
    ];
    private static readonly FilterOperation[] NumericOperations = Enum.GetValues<FilterOperation>()
        .Where(operation => operation is not (FilterOperation.Contains or FilterOperation.StartsWith or FilterOperation.EndsWith))
        .ToArray();
    private static readonly FilterOperation[] EqualityOperations =
    [
        FilterOperation.Equals,
        FilterOperation.NotEquals
    ];

    private sealed record EnumOption(string Name, string DisplayName);

    public static CultureInfo GetPersianCulture()
    {
        var culture = new CultureInfo("fa-IR");
        var formatInfo = culture.DateTimeFormat;

        formatInfo.AbbreviatedDayNames =
        [
            "ی",
            "د",
            "س",
            "چ",
            "پ",
            "ج",
            "ش"
        ];

        formatInfo.DayNames =
        [
            "یکشنبه",
            "دوشنبه",
            "سه شنبه",
            "چهار شنبه",
            "پنجشنبه",
            "جمعه",
            "شنبه"
        ];

        var monthNames = new[]
        {
            "فروردین",
            "اردیبهشت",
            "خرداد",
            "تیر",
            "مرداد",
            "شهریور",
            "مهر",
            "آبان",
            "آذر",
            "دی",
            "بهمن",
            "اسفند",
            ""
        };

        formatInfo.AbbreviatedMonthNames =
            formatInfo.MonthNames =
            formatInfo.MonthGenitiveNames =
            formatInfo.AbbreviatedMonthGenitiveNames = monthNames;

        formatInfo.AMDesignator = "ق.ظ";
        formatInfo.PMDesignator = "ب.ظ";
        formatInfo.ShortDatePattern = "yyyy/MM/dd";
        formatInfo.LongDatePattern = "dddd, dd MMMM, yyyy";
        formatInfo.FirstDayOfWeek = DayOfWeek.Saturday;

        Calendar calendar = new PersianCalendar();

        var cultureField = culture.GetType().GetField(
            "calendar",
            BindingFlags.NonPublic | BindingFlags.Instance);

        cultureField?.SetValue(culture, calendar);

        var calendarField = formatInfo.GetType().GetField(
            "calendar",
            BindingFlags.NonPublic | BindingFlags.Instance);

        calendarField?.SetValue(formatInfo, calendar);

        culture.NumberFormat.NumberDecimalSeparator = ".";
        culture.NumberFormat.DigitSubstitution = DigitShapes.NativeNational;
        culture.NumberFormat.NumberNegativePattern = 0;

        return culture;
    }
    [Parameter] public string Title { get; set; } = "";
    [Parameter, EditorRequired] public string ColumnName { get; set; } = "";
    [Parameter] public bool Sortable { get; set; } = true;
    [Parameter] public bool UseFilter { get; set; }
    [Parameter] public bool Searchable { get; set; } = true;
    [Parameter] public string? CurrentSearch { get; set; }
    [Parameter] public EventCallback<(string ColumnName, string SearchTerm)> OnColumnSearchEvent { get; set; }
    [Parameter] public FilterType FilterType { get; set; } = FilterType.String;
    [Parameter] public Type? EnumType { get; set; }
    [Parameter] public string SortedColumn { get; set; } = "";
    [Parameter] public string SortedOrder { get; set; } = "";
    [Parameter] public FilterData? CurrentFilter { get; set; }
    [Parameter] public EventCallback<(string SortOrder, string ColumnName)> OnSortEvent { get; set; }
    [Parameter] public EventCallback<FilterData> OnFilterEvent { get; set; }

    private FilterOperation _operation = FilterOperation.Contains;
    private string? _value;
    private string? _value2;
    private string? _searchValue;
    private DateTime? _dateValue;
    private DateTime? _dateValue2;
    private bool _parametersInitialized;
    private string? _lastCurrentSearch;
    private FilterData? _lastCurrentFilter;
    private FilterType _lastFilterType;
    private bool HasFilter => CurrentFilter is { IsActive: true };
    private bool HasSearch => !string.IsNullOrWhiteSpace(CurrentSearch);
    private string FilterIcon => HasFilter ? Icons.Material.Filled.FilterAlt : Icons.Material.Filled.FilterAltOff;
    private string MenuIcon => Searchable && UseFilter
        ? Icons.Material.Filled.Tune
        : Searchable ? Icons.Material.Filled.Search : FilterIcon;
    private string SortIcon => SortedColumn != ColumnName ? Icons.Material.Filled.UnfoldMore :
        SortedOrder == "Acs" ? Icons.Material.Filled.ArrowUpward : Icons.Material.Filled.ArrowDownward;

    private IReadOnlyList<FilterOperation> AvailableOperations => FilterType switch
    {
        FilterType.Numeric or FilterType.DateTime => NumericOperations,
        FilterType.Enum or FilterType.Boolean => EqualityOperations,
        _ => TextOperations
    };

    private IReadOnlyList<EnumOption> EnumOptions =>
        EnumType is null
            ? Array.Empty<EnumOption>()
            : EnumOptionsCache.GetOrAdd(EnumType, static enumType =>
                Enum.GetNames(enumType)
                    .Select(name =>
                    {
                        var enumMember = enumType.GetField(name);
                        var displayName = enumMember?.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? name;
                        return new EnumOption(name, displayName);
                    })
                    .ToArray());

    private string OperationText(FilterOperation op)
    {
        if (FilterType == FilterType.DateTime)
        {
            return op switch
            {
                FilterOperation.Equals => "برابر باشد",
                FilterOperation.NotEquals => "برابر نباشد",
                FilterOperation.GreaterThan => "بعد از",
                FilterOperation.GreaterThanOrEqual => "بعد از یا برابر",
                FilterOperation.LessThan => "قبل از",
                FilterOperation.LessThanOrEqual => "قبل از یا برابر",
                FilterOperation.Between => "بین دو تاریخ",
                _ => op.ToString()
            };
        }

        return op switch
        {
            FilterOperation.Contains => "شامل",
            FilterOperation.Equals => "برابر باشد",
            FilterOperation.NotEquals => "برابر نباشد",
            FilterOperation.GreaterThan => "بزرگ‌تر از",
            FilterOperation.GreaterThanOrEqual => "بزرگ‌تر یا مساوی",
            FilterOperation.LessThan => "کوچک‌تر از",
            FilterOperation.LessThanOrEqual => "کوچک‌تر یا مساوی",
            FilterOperation.StartsWith => "شروع با",
            FilterOperation.EndsWith => "پایان با",
            FilterOperation.Between => "بین",
            _ => op.ToString()
        };
    }

    protected override void OnParametersSet()
    {
        if (!_parametersInitialized || !string.Equals(_lastCurrentSearch, CurrentSearch, StringComparison.Ordinal))
        {
            _searchValue = CurrentSearch;
            _lastCurrentSearch = CurrentSearch;
        }

        if (!_parametersInitialized ||
            !ReferenceEquals(_lastCurrentFilter, CurrentFilter) ||
            _lastFilterType != FilterType)
        {
            if (CurrentFilter is not null)
            {
                _operation = CurrentFilter.Operation;
                _value = CurrentFilter.Value;
                _value2 = CurrentFilter.Value2;
                _dateValue = ParseFilterDate(CurrentFilter.Value);
                _dateValue2 = ParseFilterDate(CurrentFilter.Value2);
            }
            else
            {
                _operation = FilterType is FilterType.Enum or FilterType.Boolean or FilterType.Numeric or FilterType.DateTime
                    ? FilterOperation.Equals
                    : FilterOperation.Contains;
                _value = null;
                _value2 = null;
                _dateValue = null;
                _dateValue2 = null;
            }

            if (FilterType is FilterType.Enum or FilterType.Boolean &&
                _operation is not (FilterOperation.Equals or FilterOperation.NotEquals))
            {
                _operation = FilterOperation.Equals;
            }

            _lastCurrentFilter = CurrentFilter;
            _lastFilterType = FilterType;
        }

        _parametersInitialized = true;
    }

    private Task ToggleSort()
    {
        var next = SortedColumn == ColumnName && SortedOrder == "Acs" ? "Desc" : "Acs";
        return OnSortEvent.InvokeAsync((next, ColumnName));
    }

    private Task SearchKeyUp(KeyboardEventArgs args) =>
        args.Key == "Enter" ? ApplyColumnSearch() : Task.CompletedTask;

    private Task ApplyColumnSearch() =>
        OnColumnSearchEvent.InvokeAsync((ColumnName, _searchValue?.Trim() ?? ""));

    private Task ClearColumnSearch()
    {
        _searchValue = "";
        return OnColumnSearchEvent.InvokeAsync((ColumnName, ""));
    }

    private static DateTime? ParseFilterDate(string? value) =>
        DateTime.TryParseExact(value, DateFilterFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var date)
            ? date
            : null;

    private Task ApplyFilter()
    {
        var isDateFilter = FilterType == FilterType.DateTime;
        var value = isDateFilter
            ? _dateValue?.ToString(DateFilterFormat, CultureInfo.InvariantCulture)
            : _value;
        var value2 = isDateFilter
            ? _dateValue2?.ToString(DateFilterFormat, CultureInfo.InvariantCulture)
            : _value2;

        var isActive = isDateFilter
            ? _dateValue.HasValue && (_operation != FilterOperation.Between || _dateValue2.HasValue)
            : !string.IsNullOrWhiteSpace(_value) &&
              (_operation != FilterOperation.Between || !string.IsNullOrWhiteSpace(_value2));

        return OnFilterEvent.InvokeAsync(new FilterData
        {
            ColumnName = ColumnName,
            Type = FilterType,
            Operation = _operation,
            Value = value,
            Value2 = value2,
            IsActive = isActive
        });
    }

    private Task ClearFilter()
    {
        _dateValue = null;
        _dateValue2 = null;
        _value = null;
        _value2 = null;

        return OnFilterEvent.InvokeAsync(new FilterData
        {
            ColumnName = ColumnName,
            Type = FilterType,
            Operation = _operation,
            Value = null,
            Value2 = null,
            IsActive = false
        });
    }
}
