namespace AtlasCaptureStudio.Core.Imaging;

public readonly record struct PixelPoint(double X, double Y, bool Inside);

public static class ImageCoordinateMap
{
    public static PixelPoint ToPixel(double mouseX, double mouseY, double viewWidth, double viewHeight, int imageWidth, int imageHeight)
    {
        if (viewWidth <= 0 || viewHeight <= 0 || imageWidth <= 0 || imageHeight <= 0)
        {
            return new PixelPoint(0, 0, false);
        }

        var scale = Math.Min(viewWidth / imageWidth, viewHeight / imageHeight);
        var displayedWidth = imageWidth * scale;
        var displayedHeight = imageHeight * scale;
        var offsetX = (viewWidth - displayedWidth) / 2d;
        var offsetY = (viewHeight - displayedHeight) / 2d;
        var x = (mouseX - offsetX) / scale;
        var y = (mouseY - offsetY) / scale;
        var inside = x >= 0 && y >= 0 && x < imageWidth && y < imageHeight;
        return new PixelPoint(x, y, inside);
    }
}
