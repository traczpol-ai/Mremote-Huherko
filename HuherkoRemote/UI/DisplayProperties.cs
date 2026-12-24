using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.Versioning;
using HuherkoRemote.Tools;
using HuherkoRemote.UI.GraphicsUtilities;

namespace HuherkoRemote.UI
{
    /// <summary>
    /// Creates a new <see cref="DisplayProperties"/> instance with the given
    /// <see cref="IGraphicsProvider"/>.
    /// </summary>
    /// <param name="graphicsProvider"></param>
    [SupportedOSPlatform("windows")]
    public class DisplayProperties(IGraphicsProvider graphicsProvider)
    {
        private readonly IGraphicsProvider _graphicsProvider = graphicsProvider.ThrowIfNull(nameof(graphicsProvider));

        public SizeF ResolutionScalingFactor => _graphicsProvider.GetResolutionScalingFactor();

        /// <summary>
        /// Creates a new <see cref="DisplayProperties"/> instance with the default
        /// <see cref="IGraphicsProvider"/> of type <see cref="GdiPlusGraphicsProvider"/>
        /// </summary>
        public DisplayProperties()
            : this(new GdiPlusGraphicsProvider())
        {
        }

        /// <summary>
        /// Scale the given nominal width value by the <see cref="ResolutionScalingFactor"/>
        /// </summary>
        /// <param name="width"></param>
        public int ScaleWidth(float width)
        {
            return CalculateScaledValue(width, ResolutionScalingFactor.Width);
        }

        /// <summary>
        /// Scale the given nominal height value by the <see cref="ResolutionScalingFactor"/>
        /// </summary>
        /// <param name="height"></param>
        public int ScaleHeight(float height)
        {
            return CalculateScaledValue(height, ResolutionScalingFactor.Height);
        }

        /// <summary>
        /// Scales the height and width of the given <see cref="Size"/> struct
        /// by the <see cref="ResolutionScalingFactor"/>
        /// </summary>
        /// <param name="size"></param>
        /// <returns></returns>
        public Size ScaleSize(Size size)
        {
            return new Size(ScaleWidth(size.Width), ScaleHeight(size.Height));
        }

        /// <summary>
        /// Scales the given image by <see cref="ResolutionScalingFactor"/>
        /// </summary>
        /// <param name="image">The image to resize.</param>
        /// <returns>The resized image.</returns>
        public Bitmap ScaleImage(Image image)
        {
            if (image == null)
                throw new ArgumentNullException(nameof(image));

            Bitmap scaled = new(ScaleWidth(image.Width), ScaleHeight(image.Height));
            scaled.SetResolution(image.HorizontalResolution, image.VerticalResolution);

            // Mirrored at its edges, the image is not mixed with the empty space around it there.
            using ImageAttributes mirrored = new();
            mirrored.SetWrapMode(WrapMode.TileFlipXY);
            using Graphics canvas = Graphics.FromImage(scaled);
            canvas.PixelOffsetMode = PixelOffsetMode.Half;
            canvas.InterpolationMode = InterpolationMode.HighQualityBicubic;
            canvas.DrawImage(image, new Rectangle(Point.Empty, scaled.Size), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, mirrored);
            return scaled;
        }

        public Bitmap ScaleImage(Icon icon)
        {
            if (icon == null)
                throw new ArgumentNullException(nameof(icon));

            return ScaleImage(icon.ToBitmap());
        }

        /// <summary>
        /// Scale the given nominal height value by the <see cref="ResolutionScalingFactor"/>
        /// </summary>
        /// <param name="width"></param>
        private int CalculateScaledValue(float value, float scalingValue)
        {
            return (int)Math.Round(value * scalingValue);
        }
    }
}