using System.Globalization;

namespace ShubhMatchManager.Services;

/// <summary>Size, weight and ARGB colour of a piece of text.</summary>
public record BioDataTextStyle(float Size, bool Bold, uint Argb)
{
    // Devanagari marks sit above and below the Latin letters, so lines need generous spacing.
    public float LineHeight => Size * 1.5f;
}

/// <summary>Measures text with the engine that draws it, so that wrapping matches what appears.</summary>
public interface IBioDataTextMeasurer
{
    float MeasureWidth(string text, BioDataTextStyle style);
}

/// <summary>Something to draw on a page. Positions are PDF points from the top left corner.</summary>
public abstract record BioDataElement;

/// <summary>One line of text; <see cref="Y"/> is its baseline.</summary>
public record BioDataText(string Text, float X, float Y, BioDataTextStyle Style) : BioDataElement;

/// <summary>A filled rectangle.</summary>
public record BioDataBox(float X, float Y, float Width, float Height, uint Argb) : BioDataElement;

/// <summary>A photo cropped to a square.</summary>
public record BioDataPhoto(string Path, float X, float Y, float Size) : BioDataElement;

/// <summary>Arranges a bio-data on A4 pages. Platform code only measures text and draws the result.</summary>
public static class BioDataPageLayout
{
    public const int PageWidth = 595;
    public const int PageHeight = 842;

    private const float Margin = 40;
    private const float ContentWidth = PageWidth - 2 * Margin;
    private const float ContentBottom = PageHeight - Margin - 20; // the footer goes below
    private const float LabelWidth = 140;
    private const float Gap = 10;
    private const float PhotoSize = 96;
    private const float HeaderPadding = 20;
    private const uint Accent = 0xFF4F46E5;

    private static readonly BioDataTextStyle NameStyle = new(22, true, 0xFFFFFFFF);
    private static readonly BioDataTextStyle HeaderStyle = new(11, false, 0xFFFFFFFF);
    private static readonly BioDataTextStyle TitleStyle = new(12, true, Accent);
    private static readonly BioDataTextStyle LabelStyle = new(10, true, 0xFF64748B);
    private static readonly BioDataTextStyle ValueStyle = new(11, false, 0xFF0F172A);
    private static readonly BioDataTextStyle FooterStyle = new(9, false, 0xFF64748B);

    /// <summary>Returns the elements of each page, in order. There is always at least one page.</summary>
    public static IReadOnlyList<IReadOnlyList<BioDataElement>> Arrange(BioDataDocument document, IBioDataTextMeasurer measurer)
    {
        var page = new List<BioDataElement>();
        var pages = new List<List<BioDataElement>> { page };
        var y = AddHeader(page, document, measurer);

        void NewPage()
        {
            pages.Add(page = new List<BioDataElement>());
            y = Margin;
        }

        foreach (var section in document.Sections)
        {
            y += 14;
            // A heading must not be left alone at the foot of a page.
            if (y + TitleStyle.LineHeight + Gap + ValueStyle.LineHeight > ContentBottom) NewPage();

            page.Add(new BioDataText(section.Title.ToUpperInvariant(), Margin, y + TitleStyle.Size, TitleStyle));
            y += TitleStyle.LineHeight;
            page.Add(new BioDataBox(Margin, y, ContentWidth, 1, 0xFFE2E8F0));
            y += Gap;

            foreach (var field in section.Fields)
            {
                var hasLabel = field.Label.Length > 0;
                var labels = hasLabel ? Wrap(field.Label, LabelStyle, LabelWidth, measurer) : [];
                var valueX = hasLabel ? Margin + LabelWidth + Gap : Margin;
                var values = Wrap(field.Value, ValueStyle, PageWidth - Margin - valueX, measurer);

                // Placed line by line, so that a long text can continue on the next page.
                for (var i = 0; i < Math.Max(labels.Count, values.Count); i++)
                {
                    if (y + ValueStyle.LineHeight > ContentBottom) NewPage();

                    var baseline = y + ValueStyle.Size;
                    if (i < labels.Count) page.Add(new BioDataText(labels[i], Margin, baseline, LabelStyle));
                    if (i < values.Count) page.Add(new BioDataText(values[i], valueX, baseline, ValueStyle));
                    y += ValueStyle.LineHeight;
                }

                y += 4;
            }
        }

        foreach (var finished in pages)
            finished.Add(new BioDataText(document.Footer, Margin, PageHeight - Margin, FooterStyle));

        return pages;
    }

    /// <summary>Draws the coloured band with name and photo, and returns where it ends.</summary>
    private static float AddHeader(List<BioDataElement> page, BioDataDocument document, IBioDataTextMeasurer measurer)
    {
        var textWidth = document.PhotoPath is null ? ContentWidth : ContentWidth - PhotoSize - Gap;
        var lines = Wrap(document.Name, NameStyle, textWidth, measurer)
            .Select(text => (Text: text, Style: NameStyle))
            .Concat(document.HeaderLines.SelectMany(line => Wrap(line, HeaderStyle, textWidth, measurer))
                .Select(text => (Text: text, Style: HeaderStyle)))
            .ToList();

        var contentHeight = Math.Max(lines.Sum(l => l.Style.LineHeight), document.PhotoPath is null ? 0 : PhotoSize);
        var height = contentHeight + 2 * HeaderPadding;
        page.Add(new BioDataBox(0, 0, PageWidth, height, Accent));

        var y = HeaderPadding;
        foreach (var (text, style) in lines)
        {
            page.Add(new BioDataText(text, Margin, y + style.Size, style));
            y += style.LineHeight;
        }

        if (document.PhotoPath is not null)
            page.Add(new BioDataPhoto(document.PhotoPath, PageWidth - Margin - PhotoSize, HeaderPadding, PhotoSize));

        return height;
    }

    /// <summary>Breaks text into lines no wider than <paramref name="width"/>, keeping its own line breaks.</summary>
    private static List<string> Wrap(string text, BioDataTextStyle style, float width, IBioDataTextMeasurer measurer)
    {
        var lines = new List<string>();
        foreach (var paragraph in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = string.Empty;
            foreach (var word in paragraph.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = line.Length == 0 ? word : $"{line} {word}";
                if (measurer.MeasureWidth(candidate, style) <= width)
                {
                    line = candidate;
                    continue;
                }

                if (line.Length > 0) lines.Add(line);
                line = string.Empty;

                // A word wider than the column is broken between characters as the reader sees
                // them, so that a Devanagari letter is never separated from its vowel sign.
                var characters = StringInfo.GetTextElementEnumerator(word);
                while (characters.MoveNext())
                {
                    var next = line + characters.GetTextElement();
                    if (line.Length > 0 && measurer.MeasureWidth(next, style) > width)
                    {
                        lines.Add(line);
                        next = characters.GetTextElement();
                    }
                    line = next;
                }
            }

            lines.Add(line);
        }

        return lines;
    }
}

/// <summary>Camera photos are often stored sideways, with an EXIF tag saying how to turn them.</summary>
public static class ExifOrientation
{
    /// <summary>
    /// The clockwise rotation, then horizontal mirroring, that shows an image with EXIF orientation
    /// <paramref name="value"/> (1-8) upright. Unknown values leave the image as it is.
    /// </summary>
    public static (int Degrees, bool Mirrored) ToTransform(int value) => value switch
    {
        2 => (0, true),
        3 => (180, false),
        4 => (180, true),
        5 => (90, true),
        6 => (90, false),
        7 => (270, true),
        8 => (270, false),
        _ => (0, false)
    };
}
