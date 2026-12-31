using GenericDataGrid.Core;
using GenericDataGrid.Demo.Models;

namespace GenericDataGrid.Demo.Services;

public sealed class ProductRepository
{
    private readonly List<Product> _data = Enumerable.Range(1, 5000).Select(i => new Product
    {
        Id = i, Name = $"Product {i:000}", Category = new[] { "Hardware", "Office", "Electronics", "Home" }[(i - 1) % 4],
        Price = 1250 + i * 37.5m, Stock = i * 7 % 83, Active = i % 5 != 0, Status = (ProductStatus)((i - 1) % 3),
        CreatedAt = new DateTime(2026, 1, 1).AddDays(i * 2).AddHours(i % 24)
    }).ToList();

    public GridResult<Product> Query(int page, int pageSize, string search, string sortColumn, string sortOrder, string filters, string columnSearches)
    {
        IEnumerable<Product> q = _data;
        if (!string.IsNullOrWhiteSpace(search))
            q = q.Where(p => $" {p.Id} {p.Name} {p.Category} {p.Price} {p.Stock} {p.Active} {p.Status} {p.CreatedAt:yyyy-MM-dd} ".Contains(search, StringComparison.OrdinalIgnoreCase));

        foreach (var encoded in columnSearches.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = encoded.IndexOf('|');
            if (separator <= 0 || separator == encoded.Length - 1) continue;

            var field = Uri.UnescapeDataString(encoded[..separator]);
            var term = Uri.UnescapeDataString(encoded[(separator + 1)..]);
            if (string.IsNullOrWhiteSpace(term)) continue;

            bool Contains(string? value) =>
                value?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;

            q = field.ToLowerInvariant() switch
            {
                "id" => q.Where(p => Contains(p.Id.ToString(System.Globalization.CultureInfo.InvariantCulture))),
                "name" => q.Where(p => Contains(p.Name)),
                "category" => q.Where(p => Contains(p.Category)),
                "price" => q.Where(p => Contains(p.Price.ToString(System.Globalization.CultureInfo.InvariantCulture))),
                "stock" => q.Where(p => Contains(p.Stock.ToString(System.Globalization.CultureInfo.InvariantCulture))),
                "active" => q.Where(p => Contains(p.Active.ToString())),
                "status" => q.Where(p => Contains(p.Status.ToString()) || Contains(p.Status.GetDisplayName())),
                _ => q
            };
        }

        foreach (var encoded in filters.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = encoded.Split('|');
            if (parts.Length < 4) continue;
            var field = parts[0];
            var op = Enum.TryParse<FilterOperation>(parts[2], out var parsedOp) ? parsedOp : FilterOperation.Contains;
            var value = Uri.UnescapeDataString(parts[3]);
            var value2 = parts.Length > 4 ? Uri.UnescapeDataString(parts[4]) : null;
            q = Filter(q, field, op, value, value2);
        }

        q = (sortColumn.ToLowerInvariant(), sortOrder) switch
        {
            ("id", "Acs") => q.OrderBy(p => p.Id),
            ("id", "Desc") => q.OrderByDescending(p => p.Id),
            ("name", "Acs") => q.OrderBy(p => p.Name),
            ("name", "Desc") => q.OrderByDescending(p => p.Name),
            ("category", "Acs") => q.OrderBy(p => p.Category),
            ("category", "Desc") => q.OrderByDescending(p => p.Category),
            ("price", "Acs") => q.OrderBy(p => p.Price),
            ("price", "Desc") => q.OrderByDescending(p => p.Price),
            ("stock", "Acs") => q.OrderBy(p => p.Stock),
            ("stock", "Desc") => q.OrderByDescending(p => p.Stock),
            ("active", "Acs") => q.OrderBy(p => p.Active),
            ("active", "Desc") => q.OrderByDescending(p => p.Active),
            ("status", "Acs") => q.OrderBy(p => p.Status),
            ("status", "Desc") => q.OrderByDescending(p => p.Status),
            ("createdat", "Acs") => q.OrderBy(p => p.CreatedAt),
            ("createdat", "Desc") => q.OrderByDescending(p => p.CreatedAt),
            _ => q.OrderBy(p => p.Id)
        };

        var count = q.Count();
        var size = Math.Clamp(pageSize, 1, 100);
        var currentPage = Math.Max(page, 1);
        var rows = q.Skip((currentPage - 1) * size).Take(size).ToList();
        return new GridResult<Product>
        {
            Items = rows, TotalCount = count, Page = currentPage,
            TotalPages = Math.Max(1, (int)Math.Ceiling(count / (double)size))
        };
    }

    private static IEnumerable<Product> Filter(
        IEnumerable<Product> source,
        string field,
        FilterOperation op,
        string value,
        string? value2)
    {
        if (field.Equals("createdAt", StringComparison.OrdinalIgnoreCase))
        {
            if (!DateTime.TryParseExact(value, "yyyy-MM-dd",
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var firstDate))
                return source;

            var first = firstDate.Date;

            if (op == FilterOperation.Between)
            {
                if (!DateTime.TryParseExact(value2, "yyyy-MM-dd",
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out var secondDate))
                    return source;

                var second = secondDate.Date;
                if (second < first)
                    (first, second) = (second, first);

                return source.Where(p => p.CreatedAt.Date >= first && p.CreatedAt.Date <= second);
            }

            return op switch
            {
                FilterOperation.Equals => source.Where(p => p.CreatedAt.Date == first),
                FilterOperation.NotEquals => source.Where(p => p.CreatedAt.Date != first),
                FilterOperation.GreaterThan => source.Where(p => p.CreatedAt.Date > first),
                FilterOperation.GreaterThanOrEqual => source.Where(p => p.CreatedAt.Date >= first),
                FilterOperation.LessThan => source.Where(p => p.CreatedAt.Date < first),
                FilterOperation.LessThanOrEqual => source.Where(p => p.CreatedAt.Date <= first),
                _ => source
            };
        }
        // Numeric operators must compare numeric values, not their string representations.
        // String comparison would make values such as "100" sort before "80".
        if (field.Equals("id", StringComparison.OrdinalIgnoreCase) ||
            field.Equals("price", StringComparison.OrdinalIgnoreCase) ||
            field.Equals("stock", StringComparison.OrdinalIgnoreCase))
        {
            if (!decimal.TryParse(value, System.Globalization.NumberStyles.Number,
                    System.Globalization.CultureInfo.InvariantCulture, out var numericValue))
                return source;

            return field.ToLowerInvariant() switch
            {
                "id" => source.Where(p => Compare(p.Id, numericValue, op)),
                "price" => source.Where(p => Compare(p.Price, numericValue, op)),
                "stock" => source.Where(p => Compare(p.Stock, numericValue, op)),
                _ => source
            };
        }

        bool Match(string target) => op switch
        {
            FilterOperation.Equals => target.Equals(value, StringComparison.OrdinalIgnoreCase),
            FilterOperation.NotEquals => !target.Equals(value, StringComparison.OrdinalIgnoreCase),
            FilterOperation.StartsWith => target.StartsWith(value, StringComparison.OrdinalIgnoreCase),
            FilterOperation.EndsWith => target.EndsWith(value, StringComparison.OrdinalIgnoreCase),
            _ => target.Contains(value, StringComparison.OrdinalIgnoreCase)
        };

        return field.ToLowerInvariant() switch
        {
            "name" => source.Where(p => Match(p.Name)),
            "category" => source.Where(p => Match(p.Category)),
            "active" => source.Where(p => Match(p.Active.ToString())),
            "status" => source.Where(p => op == FilterOperation.NotEquals
                ? !p.Status.ToString().Equals(value, StringComparison.OrdinalIgnoreCase)
                : p.Status.ToString().Equals(value, StringComparison.OrdinalIgnoreCase)),
            _ => source
        };
    }

    private static bool Compare(decimal actual, decimal expected, FilterOperation op) => op switch
    {
        FilterOperation.Equals => actual == expected,
        FilterOperation.NotEquals => actual != expected,
        FilterOperation.GreaterThan => actual > expected,
        FilterOperation.GreaterThanOrEqual => actual >= expected,
        FilterOperation.LessThan => actual < expected,
        FilterOperation.LessThanOrEqual => actual <= expected,
        FilterOperation.Between => actual >= expected,
        _ => actual == expected
    };
}
