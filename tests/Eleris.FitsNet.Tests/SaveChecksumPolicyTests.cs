namespace Eleris.FitsNet.Tests;

/// <summary>The checksum policy of a save: validated by every <c>Save</c>, and applied to the primary HDU written for an empty file.</summary>
public class SaveChecksumPolicyTests
{
    private static byte[] Saved(ChecksumPolicy policy)
    {
        using var stream = new MemoryStream();
        new FitsFile().Save(stream, policy);
        return stream.ToArray();
    }

    [Fact]
    public async Task An_empty_file_saved_with_Always_has_valid_checksums()
    {
        byte[] bytes = Saved(ChecksumPolicy.Always);
        using var file = FitsFile.Read(new MemoryStream(bytes));
        var result = Assert.Single(file.VerifyChecksums());
        Assert.Equal(ChecksumStatus.Valid, result.Checksum);
        Assert.Equal(ChecksumStatus.Valid, result.DataSum);

        using var asynchronous = new MemoryStream();
        await new FitsFile().SaveAsync(asynchronous, ChecksumPolicy.Always);
        Assert.True(asynchronous.ToArray().AsSpan().IndexOf("CHECKSUM"u8) >= 0);
    }

    [Theory]
    [InlineData(ChecksumPolicy.Auto)]
    [InlineData(ChecksumPolicy.Never)]
    public void An_empty_file_has_no_checksums_otherwise(ChecksumPolicy policy) =>
        Assert.True(Saved(policy).AsSpan().IndexOf("CHECKSUM"u8) < 0);

    [Fact]
    public async Task An_unknown_policy_is_refused_before_anything_is_written()
    {
        const ChecksumPolicy unknown = (ChecksumPolicy)7;
        var file = new FitsFile().Add(ImageHdu.Create<short>([1, 2], [2]));
        using var stream = new MemoryStream();
        Assert.Throws<ArgumentOutOfRangeException>("checksums", () => file.Save(stream, unknown));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>("checksums", () => file.SaveAsync(stream, unknown));
        Assert.Equal(0, stream.Length);

        string directory = Directory.CreateTempSubdirectory().FullName;
        try
        {
            string path = Path.Combine(directory, "unknown.fits");
            Assert.Throws<ArgumentOutOfRangeException>("checksums", () => file.Save(path, unknown));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>("checksums", () => file.SaveAsync(path, unknown));
            Assert.Empty(Directory.GetFileSystemEntries(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
