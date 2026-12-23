using Android.Graphics.Pdf;
// Aliased: several of these type names also exist in Microsoft.Maui.Graphics.
using Droid = Android.Graphics;

namespace ShubhMatchManager.Services;

/// <summary>
/// Writes bio-data PDFs with Android's own PdfDocument. Text goes through the system text engine,
/// which shapes Devanagari and falls back to a Devanagari font.
/// </summary>
public sealed class AndroidBioDataPdfWriter(ILogger<AndroidBioDataPdfWriter>? logger = null) : IBioDataPdfWriter
{
    public Task WriteAsync(BioDataDocument document, string filePath) => Task.Run(() => Write(document, filePath));

    private void Write(BioDataDocument document, string filePath)
    {
        using var painter = new Painter(logger);
        var pages = BioDataPageLayout.Arrange(document, painter);

        using var pdf = new PdfDocument();
        try
        {
            for (var i = 0; i < pages.Count; i++)
            {
                using var builder = new PdfDocument.PageInfo.Builder(BioDataPageLayout.PageWidth, BioDataPageLayout.PageHeight, i + 1);
                using var info = builder.Create()!;
                var page = pdf.StartPage(info)!;
                try
                {
                    painter.Draw(page.Canvas!, pages[i]);
                }
                finally
                {
                    // Close() refuses an unfinished page, which would hide the real failure.
                    pdf.FinishPage(page);
                }
            }

            using var stream = System.IO.File.Create(filePath);
            pdf.WriteTo(stream);
        }
        finally
        {
            pdf.Close();
        }
    }

    private sealed class Painter(ILogger? logger) : IBioDataTextMeasurer, IDisposable
    {
        private readonly Dictionary<BioDataTextStyle, Droid.Paint> _textPaints = new();

        public float MeasureWidth(string text, BioDataTextStyle style) => PaintFor(style).MeasureText(text);

        public void Draw(Droid.Canvas canvas, IEnumerable<BioDataElement> elements)
        {
            foreach (var element in elements)
            {
                switch (element)
                {
                    case BioDataText text:
                        canvas.DrawText(text.Text, text.X, text.Y, PaintFor(text.Style));
                        break;
                    case BioDataBox box:
                        using (var fill = new Droid.Paint { Color = ToColor(box.Argb) })
                            canvas.DrawRect(box.X, box.Y, box.X + box.Width, box.Y + box.Height, fill);
                        break;
                    case BioDataPhoto photo:
                        DrawPhoto(canvas, photo);
                        break;
                }
            }
        }

        private Droid.Paint PaintFor(BioDataTextStyle style)
        {
            if (_textPaints.TryGetValue(style, out var paint)) return paint;

            // Sub-pixel, unhinted glyph positions: a canvas unit here is a point, not a screen pixel.
            paint = new Droid.Paint(Droid.PaintFlags.AntiAlias | Droid.PaintFlags.SubpixelText | Droid.PaintFlags.LinearText)
            {
                TextSize = style.Size,
                Color = ToColor(style.Argb)
            };
            paint.SetTypeface(style.Bold ? Droid.Typeface.DefaultBold : Droid.Typeface.Default);
            return _textPaints[style] = paint;
        }

        private static Droid.Color ToColor(uint argb) => new(unchecked((int)argb));

        private void DrawPhoto(Droid.Canvas canvas, BioDataPhoto photo)
        {
            // Three pixels per point (216 dpi) is sharp in print without bloating the file.
            using var bitmap = LoadUpright(photo.Path, (int)photo.Size * 3);
            if (bitmap is null)
            {
                logger?.LogWarning("A photo could not be decoded and was left out of the PDF.");
                return;
            }

            var side = Math.Min(bitmap.Width, bitmap.Height);
            var left = (bitmap.Width - side) / 2;
            var top = (bitmap.Height - side) / 2;
            using var source = new Droid.Rect(left, top, left + side, top + side);
            using var target = new Droid.RectF(photo.X, photo.Y, photo.X + photo.Size, photo.Y + photo.Size);
            using var paint = new Droid.Paint(Droid.PaintFlags.FilterBitmap);
            canvas.DrawBitmap(bitmap, source, target, paint);
        }

        /// <summary>Decodes a photo at reduced size, turned as its EXIF tag says. Null if unreadable.</summary>
        private Droid.Bitmap? LoadUpright(string path, int minimumSide)
        {
            using var options = new Droid.BitmapFactory.Options { InJustDecodeBounds = true };
            Droid.BitmapFactory.DecodeFile(path, options);
            if (options.OutWidth <= 0 || options.OutHeight <= 0) return null;

            // Camera photos are many megapixels; decode only what the page needs.
            var sample = 1;
            while (Math.Min(options.OutWidth, options.OutHeight) / (sample * 2) >= minimumSide) sample *= 2;
            options.InSampleSize = sample;
            options.InJustDecodeBounds = false;

            var bitmap = Droid.BitmapFactory.DecodeFile(path, options);
            if (bitmap is null) return null;

            var (degrees, mirrored) = ExifOrientation.ToTransform(ReadOrientationTag(path));
            if (degrees == 0 && !mirrored) return bitmap;

            using var matrix = new Droid.Matrix();
            matrix.SetRotate(degrees);
            if (mirrored) matrix.PostScale(-1, 1);
            var upright = Droid.Bitmap.CreateBitmap(bitmap, 0, 0, bitmap.Width, bitmap.Height, matrix, true);
            bitmap.Dispose();
            return upright;
        }

        private int ReadOrientationTag(string path)
        {
            try
            {
                using var exif = new Android.Media.ExifInterface(path);
                return exif.GetAttributeInt(Android.Media.ExifInterface.TagOrientation, 1);
            }
            catch (Java.IO.IOException ex)
            {
                // The photo is still usable, only possibly sideways.
                logger?.LogWarning(ex, "A photo's orientation could not be read.");
                return 1;
            }
        }

        public void Dispose()
        {
            foreach (var paint in _textPaints.Values) paint.Dispose();
        }
    }
}
