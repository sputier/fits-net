using Eleris.FitsNet.Compression;

namespace Eleris.FitsNet.Tests;

/// <summary>Compression can be cancelled, as decompression can.</summary>
public class CompressCancellationTests
{
    private static ImageHdu Image() => ImageHdu.Create<short>(Enumerable.Range(0, 64 * 64).Select(i => (short)(i % 100)).ToArray(), 64, 64);

    [Theory]
    [InlineData(CompressionAlgorithm.Rice, 1)]
    [InlineData(CompressionAlgorithm.Rice, -1)]
    [InlineData(CompressionAlgorithm.HCompress, -1)]
    public void A_cancelled_token_stops_the_compression(CompressionAlgorithm algorithm, int degree)
    {
        var cancelled = new CancellationToken(canceled: true);
        var options = new CompressionOptions { Algorithm = algorithm, MaxDegreeOfParallelism = degree };
        Assert.ThrowsAny<OperationCanceledException>(() => CompressedImageHdu.Compress(Image(), options, cancelled));
        Assert.ThrowsAny<OperationCanceledException>(() => Image().Compress(options, cancelled));
    }

    // cancels while the pixels are read: the compression is then stopped by the check made before each tile
    private sealed class CancellingSource(byte[] data, CancellationTokenSource source) : DataSource
    {
        public override long Length => data.Length;

        public override byte[] ReadAll()
        {
            source.Cancel();
            return data;
        }

        public override void ReadRange(long offset, Span<byte> destination) => data.AsSpan((int)offset, destination.Length).CopyTo(destination);

        public override void CopyTo(Stream destination, CancellationToken cancellationToken = default) => destination.Write(data);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void A_token_cancelled_after_the_pixels_are_read_stops_before_the_tiles(int degree)
    {
        using var source = new CancellationTokenSource();
        var image = Image();
        image.Source = new CancellingSource(image.Source.ReadAll(), source);
        var options = new CompressionOptions { MaxDegreeOfParallelism = degree };
        Assert.ThrowsAny<OperationCanceledException>(() => image.Compress(options, source.Token));
        Assert.True(source.IsCancellationRequested);
    }

    [Fact]
    public void A_token_that_is_not_cancelled_changes_nothing()
    {
        using var source = new CancellationTokenSource();
        var expected = Image().Compress();
        var actual = Image().Compress(null, source.Token);
        Assert.Equal(expected.Source.ReadAll(), actual.Source.ReadAll());
        Assert.Equal(expected.Header.ToBytes(), actual.Header.ToBytes());
    }
}
