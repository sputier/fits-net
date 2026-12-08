namespace Eleris.FitsNet.Tests;

/// <summary>
/// What parsing a header allocates per card: a hostile file is mostly headers, so this is the factor between its size and the memory it
/// costs (<c>docs/reliability.md</c>).
/// </summary>
public class HeaderAllocationTests
{
    private const int Blocks = 1000;

    private static byte[] Header(string card)
    {
        var bytes = new byte[Blocks * 2880];
        Array.Fill(bytes, (byte)' ');
        for (int offset = 0; offset < bytes.Length - 80; offset += 80)
            System.Text.Encoding.ASCII.GetBytes(card, bytes.AsSpan(offset, card.Length));
        "END"u8.CopyTo(bytes.AsSpan(bytes.Length - 80));
        return bytes;
    }

    private static double BytesPerCard(string card)
    {
        byte[] bytes = Header(card);
        var options = new FitsReadOptions(MaxHeaderBlocks: Blocks);
        FitsHeader.Read(new MemoryStream(bytes), options);   // warm up
        var stream = new MemoryStream(bytes);
        long before = GC.GetAllocatedBytesForCurrentThread();
        var header = FitsHeader.Read(stream, options);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(Blocks * 36 - 1, header.Count);
        return (double)allocated / header.Count;
    }

    // measured: about 330 and 410 bytes; 515 and 595 with a temporary copy of the 80 characters of each card
    [Fact]
    public void A_blank_card_allocates_less_than_420_bytes() => Assert.InRange(BytesPerCard(""), 184, 420);

    [Fact]
    public void A_value_card_allocates_less_than_500_bytes() => Assert.InRange(BytesPerCard("KEY     =                    1 / c"), 184, 500);

    // the most expensive card: a string as long as a card allows (about 520 bytes; 1070 when it was built character by character)
    [Fact]
    public void A_long_string_card_allocates_less_than_700_bytes() =>
        Assert.InRange(BytesPerCard("KEY     = '" + new string('x', 68) + "'"), 184, 700);
}

/// <summary>A string value is read the same whether it has doubled quotes, trailing blanks or no closing quote.</summary>
public class CardStringParsingTests
{
    [Theory]
    [InlineData("'abc'", "abc")]
    [InlineData("'abc   '", "abc")]
    [InlineData("''", "")]
    [InlineData("''''", "'")]
    [InlineData("'a''b'", "a'b")]
    [InlineData("'''a''  '", "'a'")]
    [InlineData("'a''' / c", "a'")]
    [InlineData("'open  ", "open")]
    [InlineData("'open''", "open'")]
    [InlineData("'", "")]
    public void The_text_between_the_quotes_is_unescaped_and_trimmed(string field, string expected) =>
        Assert.Equal(expected, FitsCardCodec.ParseValueField(field, strict: false).Value);

    [Theory]
    [InlineData("'open")]
    [InlineData("'open''")]
    [InlineData("'")]
    public void An_unterminated_string_is_refused_in_strict_mode(string field) =>
        Assert.Throws<FitsException>(() => FitsCardCodec.ParseValueField(field, strict: true));
}
