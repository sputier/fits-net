using Eleris.FitsNet.Compression;

namespace Eleris.FitsNet.Tests;

/// <summary>The largest tile is the same for writing and reading: what <c>Compress</c> accepts can be read back.</summary>
public class CompressionTileCeilingTests
{
    private const long Ceiling = 1L << 28;

    private static CompressedImageHdu Forged(long tilePixels)
    {
        var compressed = CompressedImageHdu.Create<int>(new int[256], [16, 16], new CompressionOptions { TileShape = [16, 16] });
        compressed.Header.Set("ZNAXIS1", tilePixels).Set("ZNAXIS2", 1L).Set("ZTILE1", tilePixels).Set("ZTILE2", 1L);
        return compressed;
    }

    [Fact]
    public void A_tile_of_the_largest_size_is_accepted_when_reading() =>
        Assert.Equal([Ceiling, 1L], Forged(Ceiling).TileShape);

    [Fact]
    public void A_larger_tile_is_refused_when_reading() =>
        Assert.Throws<FitsException>(() => Forged(Ceiling + 1).TileShape);

    [Fact]
    public void The_writer_accepts_the_largest_size_and_no_more()
    {
        CompressedImageHdu.RequireWritableTile([Ceiling], [Ceiling], "options");
        Assert.Throws<ArgumentException>(() => CompressedImageHdu.RequireWritableTile([Ceiling + 1], [Ceiling + 1], "options"));
    }

    [Fact]
    public void A_larger_tile_is_refused_when_compressing_before_the_pixels_are_read()
    {
        // a one-dimensional image: its default tile is the whole row. The data of the file are never read, so they can stay empty.
        string path = Path.Combine(Path.GetTempPath(), "fitsnet-ceiling-" + Guid.NewGuid().ToString("N") + ".fits");
        try
        {
            byte[] header = new FitsHeader().Set("SIMPLE", true).Set("BITPIX", 8).Set("NAXIS", 1).Set("NAXIS1", Ceiling + 1).ToBytes();
            using (var stream = File.Create(path))
            {
                stream.Write(header);
                stream.SetLength(header.Length + (Ceiling + 1 + 2879) / 2880 * 2880);
            }

            using var file = FitsFile.Open(path);
            var image = (ImageHdu)file.Primary;
            var options = new CompressionOptions { Algorithm = CompressionAlgorithm.NoCompress };

            long before = GC.GetAllocatedBytesForCurrentThread();
            var error = Assert.Throws<ArgumentException>(() => image.Compress(options));
            Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 1_000_000, "the pixels were read before the refusal");
            Assert.Equal("options", error.ParamName);
            Assert.Contains("TileShape", error.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_tile_shape_larger_than_the_image_counts_only_the_pixels_of_the_image()
    {
        var compressed = CompressedImageHdu.Create<int>(Enumerable.Range(0, 64).ToArray(), [8, 8],
            new CompressionOptions { TileShape = [1L << 40, 1L << 40] });
        Assert.Equal(Enumerable.Range(0, 64).ToArray(), compressed.ReadPixels<int>());
    }
}
