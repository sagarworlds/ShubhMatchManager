using System.Globalization;
using ShubhMatchManager.Models;

namespace ShubhMatchManager.Converters;

// ── Gender to Color ─────────────────────────────────────────────────────────
public class GenderToColorConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is Gender g)
            return g == Gender.Male
                ? Application.Current!.Resources["MaleColor"]
                : Application.Current!.Resources["FemaleColor"];
        return Colors.Gray;
    }
    public object? ConvertBack(object? value, Type t, object? p, CultureInfo c) => null;
}

// ── Match Status to Color ───────────────────────────────────────────────────
public class StatusToColorConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is MatchStatus s)
            return s switch
            {
                MatchStatus.Suggested => Application.Current!.Resources["StatusSuggested"],
                MatchStatus.FamilyContacted => Application.Current!.Resources["StatusContacted"],
                MatchStatus.MeetingDone => Application.Current!.Resources["StatusMeeting"],
                MatchStatus.Accepted => Application.Current!.Resources["StatusAccepted"],
                MatchStatus.Rejected => Application.Current!.Resources["StatusRejected"],
                MatchStatus.Married => Application.Current!.Resources["StatusMarried"],
                _ => Colors.Gray
            };
        return Colors.Gray;
    }
    public object? ConvertBack(object? value, Type t, object? p, CultureInfo c) => null;
}

// ── Status to Label Text ────────────────────────────────────────────────────
public class StatusToLabelConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is MatchStatus s)
            return s switch
            {
                MatchStatus.Suggested => "Suggested",
                MatchStatus.FamilyContacted => "Family Contacted",
                MatchStatus.MeetingDone => "Meeting Done",
                MatchStatus.Accepted => "Accepted",
                MatchStatus.Rejected => "Rejected",
                MatchStatus.Married => "Married 🎉",
                _ => s.ToString()
            };
        return value?.ToString() ?? string.Empty;
    }
    public object? ConvertBack(object? value, Type t, object? p, CultureInfo c) => null;
}

// ── Bool to Visibility ──────────────────────────────────────────────────────
public class BoolToVisibilityConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool isVisible = value is bool b && b;
        bool invert = parameter?.ToString() == "invert";
        return invert ? !isVisible : isVisible;
    }
    public object? ConvertBack(object? value, Type t, object? p, CultureInfo c) => null;
}

// ── Currency Formatter ──────────────────────────────────────────────────────
public class CurrencyFormatConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        decimal amount = value switch
        {
            decimal d => d,
            double d => (decimal)d,
            int i => i,
            _ => 0
        };
        return $"₹{amount:N0}";
    }
    public object? ConvertBack(object? value, Type t, object? p, CultureInfo c) => null;
}

// ── Variance to Color ───────────────────────────────────────────────────────
public class VarianceToColorConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is VarianceType vt)
            return vt switch
            {
                VarianceType.Concession => Application.Current!.Resources["Success"],
                VarianceType.Surcharge => Application.Current!.Resources["Warning"],
                _ => Application.Current!.Resources["TextMuted"]
            };
        return Colors.Gray;
    }
    public object? ConvertBack(object? value, Type t, object? p, CultureInfo c) => null;
}

// ── Variance to Icon ────────────────────────────────────────────────────────
public class VarianceToIconConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is VarianceType vt)
            return vt switch
            {
                VarianceType.Concession => "↓",
                VarianceType.Surcharge => "↑",
                _ => "✓"
            };
        return "✓";
    }
    public object? ConvertBack(object? value, Type t, object? p, CultureInfo c) => null;
}

// ── Variance to Label ───────────────────────────────────────────────────────
public class VarianceToLabelConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is VarianceType vt)
            return vt switch
            {
                VarianceType.Concession => "Concession",
                VarianceType.Surcharge => "Extra Charge",
                _ => "Standard Rate"
            };
        return string.Empty;
    }
    public object? ConvertBack(object? value, Type t, object? p, CultureInfo c) => null;
}

// ── Compatibility Score to Color ────────────────────────────────────────────
public class ScoreToColorConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        int score = value switch { int i => i, _ => 0 };
        return score switch
        {
            >= 85 => Application.Current!.Resources["Success"],
            >= 70 => Color.FromArgb("#22C55E"),
            >= 55 => Color.FromArgb("#EAB308"),
            >= 40 => Application.Current!.Resources["Warning"],
            _ => Application.Current!.Resources["Danger"]
        };
    }
    public object? ConvertBack(object? value, Type t, object? p, CultureInfo c) => null;
}

// ── Null/Empty to Placeholder ────────────────────────────────────────────────
public class NullToPlaceholderConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var str = value?.ToString();
        if (string.IsNullOrWhiteSpace(str))
            return parameter?.ToString() ?? "—";
        return str;
    }
    public object? ConvertBack(object? value, Type t, object? p, CultureInfo c) => null;
}

// ── Gender to Icon/Label ────────────────────────────────────────────────────
public class GenderToIconConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is Gender g)
            return g == Gender.Male ? "👨" : "👩";
        return "👤";
    }
    public object? ConvertBack(object? value, Type t, object? p, CultureInfo c) => null;
}

// ── Active Filter Background Converter ──────────────────────────────────────
public class ActiveFilterConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        string currentFilter = value?.ToString() ?? "All";
        string targetFilter = parameter?.ToString() ?? "All";

        bool isActive = string.Equals(currentFilter, targetFilter, StringComparison.OrdinalIgnoreCase);

        return isActive
            ? Application.Current!.Resources["Primary"]
            : Application.Current!.Resources["SurfaceVariant"];
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
}

// ── Active Filter Text Color Converter ──────────────────────────────────────
public class ActiveFilterTextColorConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        string currentFilter = value?.ToString() ?? "All";
        string targetFilter = parameter?.ToString() ?? "All";

        bool isActive = string.Equals(currentFilter, targetFilter, StringComparison.OrdinalIgnoreCase);

        if (isActive)
            return Colors.White;

        return Application.Current!.Resources["TextSecondary"];
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
}

// ── Index to Bool (tab visibility) ─────────────────────────────────────────────
public class IndexToBoolConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is int index && parameter is string paramStr && int.TryParse(paramStr, out int expected))
            return index == expected;
        return false;
    }
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
}
