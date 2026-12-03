namespace Eleris.FitsNet.Tests;

/// <summary>Every public way of reading refuses invalid options the same way, instead of blaming the file.</summary>
public class ReadOptionsValidationTests
{
    public static TheoryData<FitsReadOptions> Invalid => new()
    {
        new FitsReadOptions(MaxHeaderBlocks: 0),
        new FitsReadOptions(MaxTotalHeaderBlocks: 0),
        new FitsReadOptions(MaxInputBytes: -1),
    };

    [Theory]
    [MemberData(nameof(Invalid))]
    public async Task Invalid_options_are_refused_by_every_reader(FitsReadOptions options)
    {
        var stream = new MemoryStream();
        new FitsFile().Add(ImageHdu.Create<byte>([0], 1)).Save(stream);
        byte[] bytes = stream.ToArray();
        string path = Path.Combine(Path.GetTempPath(), "fitsnet-options-" + Guid.NewGuid().ToString("N") + ".fits");
        File.WriteAllBytes(path, bytes);
        try
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => FitsFile.Open(path, options));
            Assert.Throws<ArgumentOutOfRangeException>(() => FitsFile.Read(new MemoryStream(bytes), options));
            Assert.Throws<ArgumentOutOfRangeException>(() => FitsHeader.Read(new MemoryStream(bytes), options));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => FitsHeader.ReadAsync(new MemoryStream(bytes), options));
            Assert.Throws<ArgumentNullException>(() => FitsHeader.Read(null!, options));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
