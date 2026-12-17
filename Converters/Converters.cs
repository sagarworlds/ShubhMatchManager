using System.Globalization;
using ShubhMatchManager.Helpers;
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
                MatchStatus.Suggested => LocalizationResourceManager.Instance.GetString("Status_Suggested", "Suggested"),
                MatchStatus.FamilyContacted => LocalizationResourceManager.Instance.GetString("Status_FamilyContacted", "Family Contacted"),
                MatchStatus.MeetingDone => LocalizationResourceManager.Instance.GetString("Status_MeetingDone", "Meeting Done"),
                MatchStatus.Accepted => LocalizationResourceManager.Instance.GetString("Status_Accepted", "Accepted"),
                MatchStatus.Rejected => LocalizationResourceManager.Instance.GetString("Status_Rejected", "Rejected"),
                MatchStatus.Married => LocalizationResourceManager.Instance.GetString("Status_Married", "Married 🎉"),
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
                VarianceType.Concession => LocalizationResourceManager.Instance.GetString("Payment_Concession", "Concession"),
                VarianceType.Surcharge => LocalizationResourceManager.Instance.GetString("Payment_ExtraCharge", "Extra Charge"),
                _ => LocalizationResourceManager.Instance.GetString("Payment_StandardRate", "Standard Rate")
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

        if (isActive)
            return Application.Current!.Resources["Primary"];

        var key = Application.Current?.RequestedTheme == AppTheme.Dark ? "SurfaceVariantDark" : "SurfaceVariant";
        return Application.Current!.Resources[key];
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

        var key = Application.Current?.RequestedTheme == AppTheme.Dark ? "TextSecondaryDark" : "TextSecondary";
        return Application.Current!.Resources[key];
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

// ── Gender String to Bool (RadioButton) ─────────────────────────────────────
public class GenderToBoolConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.OrdinalIgnoreCase);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool isChecked && isChecked ? parameter?.ToString() : Binding.DoNothing;
}

// ── Bool to Color (Marriage Case Status) ────────────────────────────────────
public class BoolToColorConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool flag = value is bool b && b;
        var key = flag ? "Success" : "Warning";
        if (Application.Current?.Resources.TryGetValue(key, out var res) == true && res is Color color)
            return color;
        return flag ? Colors.Green : Colors.Orange;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
}

// ── Bool to Status Label (Marriage Case Status) ─────────────────────────────
public class BoolToStatusConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool closed && closed
            ? LocalizationResourceManager.Instance.GetString("Marriage_CaseClosed", "Case Closed")
            : LocalizationResourceManager.Instance.GetString("Marriage_CaseOpen", "Open");

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
}

// ── Inverted Bool ───────────────────────────────────────────────────────────
public class InvertedBoolConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool b ? !b : true;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool b ? !b : Binding.DoNothing;
}

// ── Non-Empty String to Bool ────────────────────────────────────────────────
public class StringNotEmptyToBoolConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => !string.IsNullOrWhiteSpace(value?.ToString());

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
}

// ── Positive Number (> threshold, default 0) to Bool ────────────────────────
public class PositiveNumberToBoolConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        decimal number = value switch
        {
            decimal d => d,
            double d => (decimal)d,
            float f => (decimal)f,
            int i => i,
            long l => l,
            _ => 0m
        };

        decimal threshold = 0m;
        if (parameter != null && decimal.TryParse(parameter.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
            threshold = parsed;

        return number > threshold;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
}

// ── Percentage (0..100) to WidthRequest ─────────────────────────────────────
public class PercentToWidthConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        double percent = value switch
        {
            double d => d,
            float f => f,
            decimal m => (double)m,
            int i => i,
            _ => 0.0
        };
        double maxWidth = 180.0;
        if (parameter != null && double.TryParse(parameter.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
            maxWidth = parsed;

        return Math.Clamp(percent, 0.0, 100.0) / 100.0 * maxWidth;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => null;
}
