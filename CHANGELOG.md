# Changelog

## Unreleased

Faster tile compression on one core, which closes the gaps measured against cfitsio (`docs/comparison.md`). The files written are the
same as before, byte for byte, except where noted.

- Rice compression is about 2 to 3 times faster (16-bit and 32-bit pixels), Rice decompression 1.2 to 1.4 times, the dequantization of
  floating point images about 4 times, and `HCOMPRESS` compression 1.2 to 1.4 times, measured with the old and the new code in the
  same process. The tests keep the first encoder, decoder, bit writer and dequantization as references and check that the bytes and
  the values are the same.
- `CompressionOptions.GzipLevel` chooses the zlib level of `GZIP_1` and `GZIP_2` (default -1: the same data as before). From .NET 9,
  level 2 gives files about as large as cfitsio's in about the same time; the default level compresses about 6 percent better and takes
  longer. The level is ignored for tables.
- Rice data with an FS code that no encoder writes (it can only be damaged data, for 4-byte pixels) is refused with a `FitsException`;
  it used to give pixels that depended on an overflow.
- Reading a long string spread over many `CONTINUE` cards takes a time proportional to their number. It grew with its square, so a
  header of a few megabytes could block the reader. The values read are the same.
- A tile holds at most 2^28 pixels (it was 2^27), and `Compress` refuses a larger one with an `ArgumentException`. It used to write
  such a tile, which could then not be read back.
- `TimeFrame.ForAxis(header, wcs)` gives the frame of the time axis of a `WorldCoordinateSystem`, whose `TimeAxis` is zero-based
  while `ForAxis(header, axis)` counts from one.
- `TimeFrame.ForAxis` refuses an axis without `CTYPEi`, which it took for a time axis. `ForAxis` and `ForColumn` refuse a number
  below 1, above 999 or, for a column, beyond `TFIELDS`.
- A time keyword that only informs and cannot be used no longer makes `TimeFrame` throw: it is left out and listed, with the
  reason, in the new `TimeFrame.IgnoredKeywords`. `TIMEUNIT`, the axis and column units, `MJDREF`, `JDREF`, `DATEREF` and
  `TIMEOFFS` still throw. A keyword with an undefined value counts as absent.
- `TimeFrame` throws a `FitsException` for a time scale or unit that is not a string, which it replaced by the default, and for a
  `TIMEOFFS` out of the range of a time, which only failed later.
- `docs/reliability.md` says that the size of a decompressed image is not capped, and how to check it on files you do not control.
- Reading a header allocates less: about 180 bytes less per card, and half as much for a long string. `docs/reliability.md` now says
  how much memory headers cost, for the limits to set on files you do not control. The default limits are unchanged.
- A `PVi_m` of a celestial axis that the projection does not use no longer makes `WorldCoordinateSystem.FromHeader` throw (`PV1_5` to
  `PV1_29` did): it is ignored and listed in the new `WorldCoordinateSystem.UnusedParameters`, like those that were already ignored
  without a word. `TPV` descriptions are unchanged.
- Every `Save` and `SaveAsync` throws an `ArgumentOutOfRangeException` for a value that is not a `ChecksumPolicy`; it behaved
  as `Always`. A file without HDUs saved with `Always` has `CHECKSUM` and `DATASUM` in the empty primary HDU written for it.
- Reading a variable-length column of empty arrays with a negative `THEAP` throws a `FitsException`, not an
  `ArgumentOutOfRangeException`.
- `FitsHeader.SetComment` refuses a comment that is not printable ASCII with an `ArgumentException`, as `Set` does. It wrote it
  as it was, which gave a file that strict reading refuses.
- `FitsFile.Open`, `FitsFile.Read` and `FitsHeader.Read` and `ReadAsync` refuse invalid `FitsReadOptions` limits with an
  `ArgumentOutOfRangeException`. Some of them reported the file as damaged instead.
- Writing a binary table column whose `TDIM` describes more elements than a cell holds throws an `ArgumentException`. A `TDIM`
  the table already has is kept; building a new table from the columns of such a file is refused.
- `PLIO_1` compression refuses a negative stored value with a `FitsException`. It stored 0 instead, which lost the data. This
  includes unsigned 16-bit pixels below 32768, stored as negative numbers.
- `Compress` throws an `ArgumentException` for an image without pixels (it threw a `FitsException`) and for floating point pixels
  left unquantized for an integer algorithm (it threw an `InvalidOperationException`).
- `WorldCoordinateSystem.Equinox` has the default of the standard when `EQUINOX` is missing: 1950 for `FK4` and `FK4-NO-E`,
  2000 for `FK5`. It was `null`.
- `CompressedImageHdu.Compress` and `ImageHdu.Compress` have an overload that takes a `CancellationToken`.

## 0.3.0

Additions only: the API and the behaviour of 0.2.0 are unchanged (checked by package validation against 0.2.0).

- `FitsImageWriter<T>` writes a file holding one image band by band, for images larger than the memory or computed a few rows at a
  time: `Create(path, header, checksums, mode, cancellationToken)` takes the header (`BITPIX`, the axes and any other card), then
  `WriteRows(plane, firstRow, rows)` takes the rows in file order, a band of whole rows of one plane at a time, and `Complete()`
  publishes the file. The writer keeps no band: each one is converted through a buffer of 256 KB, so its memory does not grow with the
  image. The file is byte for byte the one `FitsFile.Save` writes for the same header and pixels, `CHECKSUM` and `DATASUM` included
  (summed while the rows are written and filled in before publication), with the guarantees of a save to a path: a temporary file
  moved in place by `Complete`, `FitsSaveMode.CreateNew` never replacing a file, and a write that fails, is cancelled or is disposed of
  before `Complete` leaving no file and an existing target untouched. Rows out of order, bands of the wrong length, extra or missing
  rows are refused with an exception, and nothing is published.

## 0.2.0

Additions only: the API and the behaviour of 0.1.0 are unchanged (checked by package validation against 0.1.0).

- Cancellation: `ImageHdu.ReadPixels`, `ReadRawPixels`, `ReadRegion`, `ReadRawRegion` and `Subimage`, `CompressedImageHdu.Decompress`,
  `ReadPixels` and `ReadRawPixels`, and `FitsFile.Save` have an overload that takes a `CancellationToken`. It is checked between blocks
  of data and between tiles. A cancelled save to a path leaves no temporary file and an existing target untouched, and a cancelled save
  restores the headers.
- `FitsFile.Save(path, checksums, FitsSaveMode.CreateNew)` never replaces a file: the temporary file is put in place by an
  operation that fails if the path exists, so a file that appears during the save is kept too, and of concurrent `CreateNew` saves to
  one path exactly one succeeds. On Windows it is the move itself. On Unix, where the move of .NET checks the path then renames, the
  path is first claimed with an exclusive creation (`O_CREAT | O_EXCL`), then the temporary file is renamed over the claim: until
  then a 16-byte file is at the path, and a process killed in between leaves it there (see `docs/files.md`). The save then throws
  `FitsFileExistsException`, an `IOException`. `FitsSaveMode.Overwrite` is the behaviour of the other overloads.
- Asynchronous I/O: `ImageHdu.ReadPixelsAsync`, `ReadRawPixelsAsync`, `ReadRegionAsync` and `ReadRawRegionAsync`,
  `CompressedImageHdu.ReadPixelsAsync` and `ReadRawPixelsAsync`, `FitsFile.SaveAsync` to a stream and to a path (with `FitsSaveMode`).
  The file is read and written with asynchronous I/O, the conversion and the decompression run between two I/O operations, and the bytes,
  the cancellation and the guarantees of the save are those of the synchronous methods.
- `ImageHdu.CreateFromPlanes<T>` makes an image from one `ReadOnlyMemory<T>` per plane, without copying them into one array or into
  the bytes of the file: they are converted a block at a time when the file is saved. The file is byte for byte the one `Create<T>` writes.

## 0.1.0

First release of `Eleris.FitsNet`: a managed .NET library (net8.0 and net10.0, no dependency) to read, write and edit FITS files.

- FITS 4.0: images, ASCII and binary tables, random groups, tile compression of images and tables, `CHECKSUM` / `DATASUM`, world
  coordinate systems (the 27 projections, spectral axes, alternate descriptions), time coordinates, the conventions of the appendices.
  Section by section status in `docs/standard-coverage.md`.
- The `SIP` and `TPV` distortion conventions are applied, in both directions, as astropy does.
- Files are opened lazily; pixels are read and written in one pass; tiles are compressed and decompressed on all the cores.
- A damaged or hostile file fails with a `FitsException`, never with an index, overflow or out-of-memory error.
- Checked against astropy, wcslib and ERFA by the test suite.

Not done yet: `-TAB`, `-GRI`, `-GRA`, `-WAT` and `-DSS` coordinates, `UT1` and `TDB` conversions, the smoothing hint of lossy
`HCOMPRESS_1` data, images of more than 2 GB read in one piece.
