namespace Eleris.FitsNet.Tests;

/// <summary>TDIM cannot describe more elements than a cell holds.</summary>
public class TableDimensionsTests
{
    private static TableColumn Column(long[] dimensions) => TableColumn.Create<short>("S", [1, 2, 3, 4, 5, 6, 7, 8], repeat: 4, dimensions: dimensions);

    [Theory]
    [InlineData(3L, 3L)]
    [InlineData(5L, 1L)]
    [InlineData(-2L, -2L)]
    [InlineData(4L, long.MaxValue)]
    public void Dimensions_that_a_cell_cannot_hold_are_refused(long first, long second) =>
        Assert.Throws<ArgumentException>(() => BinaryTableHdu.Create([Column([first, second])]));

    [Fact]
    public void An_empty_list_of_dimensions_is_refused() =>
        Assert.Throws<ArgumentException>(() => BinaryTableHdu.Create([Column([])]));

    [Theory]
    [InlineData(2L, 2L)]
    [InlineData(3L, 1L)] // the standard allows fewer elements than the repeat count
    [InlineData(0L, 7L)]
    public void Dimensions_that_fit_in_a_cell_are_written(long first, long second)
    {
        var table = BinaryTableHdu.Create([Column([first, second])]);
        Assert.Equal([first, second], table.Columns[0].Dimensions!);
    }

    [Fact]
    public void A_table_read_with_impossible_dimensions_can_still_be_modified()
    {
        var table = BinaryTableHdu.Create([Column([2, 2])]);
        table.Header.Set("TDIM1", "(3,3)");
        table.RemoveRows(0, 1);
        table.AddColumn(TableColumn.Create<int>("N", [7]));
        Assert.Equal("(3,3)", table.Header.Get<string>("TDIM1"));
        Assert.Equal([5, 6, 7, 8], table.ReadColumn<short>(0));
        Assert.Throws<ArgumentException>(() => table.AddColumn(Column([5, 5])));
    }
}
