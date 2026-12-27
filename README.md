# EbcdicConvert

Converts files between EBCDIC and UTF-8, using the code pages that ship with .NET.

## Download

Get `EbcdicConvert-<version>-win-x64.zip` from the
[latest release](https://github.com/kreaton/EbcdicConvert/releases/latest) and unpack it anywhere.
`ebcdic.exe` is a single file and does not need .NET installed.

## Use

```
ebcdic decode input.ebc output.txt          EBCDIC to UTF-8
ebcdic encode input.txt output.ebc          UTF-8 to EBCDIC
ebcdic list                                 the available code pages
```

| Option | Meaning |
| --- | --- |
| `-c`, `--codepage` | EBCDIC code page. Default 277 (Danish/Norwegian). 1142 is the same with € instead of ¤. |
| `-r`, `--record-length` | Fixed-length records, such as 80, with no line ends. Padding spaces are removed or added. |
| `-n`, `--newline` | Line end that `encode` writes: `nel` (0x15, default), `lf` (0x25) or `crlf` (0x0D25). `decode` accepts all three. |
| `-t`, `--text-encoding` | Encoding of the text side. Default utf-8. |
| `--raw` | Translate one to one and leave line ends alone. |
| `--lossy` | Replace what cannot be converted. Without it, the conversion stops and says where. |
| `-f`, `--force` | Overwrite the output file. |

Only text can be converted. Records with packed decimal (COMP-3) or binary fields need to be
split into fields first.

## How it works

EBCDIC is a family of code pages. In each one a byte stands for one character, but which character
depends on the page: 0x5B is `$` in the American page 37 and `Å` in the Danish page 277. Nothing in
a file says which page it uses, so you have to know, and give it with `--codepage`.

The program goes through Unicode in both directions:

```
decode:  EBCDIC bytes  ->  Unicode characters  ->  UTF-8 bytes
encode:  UTF-8 bytes   ->  Unicode characters  ->  EBCDIC bytes
```

| File | What it does |
| --- | --- |
| `Program.cs` | The command line, opening and saving files, and error messages. |
| `CodePages.cs` | Finds the code page. |
| `Converter.cs` | The conversion: line ends, records and characters that do not fit. |

### Code pages

The translation tables are not in this project. They come with .NET, in `CodePagesEncodingProvider`.
Windows numbers some of them differently from IBM (IBM 277 is Windows 20277), so `CodePages.cs`
accepts both numbers as well as names such as `IBM277`. To tell EBCDIC pages from all the others,
it checks that `A` is encoded as 0xC1.

### Line ends

Mainframe text can end its lines with NEL (0x15), LF (0x25) or CR+LF (0x0D25). .NET translates 0x15
to the Unicode character NEL (U+0085) and 0x25 to LF in most pages, but the other way round in 1047
and 924. So the program does not leave line ends to the code page. It handles them as bytes:

- `decode` looks for the line end bytes, translates the text between them, and writes a normal line
  end for the system it runs on. A CR that is not followed by NEL or LF is kept as data.
- `encode` splits the text at LF or CR+LF, translates each line, and writes the bytes chosen with
  `--newline`.

With `--raw` all of this is skipped, and every byte or character is translated as it is.

### Fixed-length records

Many mainframe files have no line ends at all; every record just has the same length. With
`--record-length`, `decode` reads that many bytes at a time, removes the padding spaces (0x40) at the
end and writes the rest as a line. `encode` does the opposite. A line that is too long, or a file that
is not a whole number of records, stops the conversion.

Because padding is removed, spaces that were really at the end of a line are lost on the text side.

### Characters that do not fit

An EBCDIC page has room for 256 characters, and Unicode has far more. By default .NET would quietly
put something else in place of a character that does not fit. The program asks .NET to raise an error
instead, and turns it into a message with the line and column (or, for `decode`, the byte offset).
`--lossy` replaces the character: with `?` in EBCDIC and with `�` (U+FFFD) in text.

### Large files and failed conversions

Files are read and written in blocks of 64 KB, so a file does not have to fit in memory. Some things
must not be cut in half between two blocks: a CR+LF, or a character such as an emoji that .NET stores
as two units. If a block ends in the middle of one, its last part is held back and put in front of
the next block.

The result is written to a temporary file next to the output file, and renamed when everything has
gone well. A failed conversion therefore never leaves half a file, or damages one that `--force` was
going to overwrite.

## Samples

`samples/danish.txt` is the UTF-8 original. `danish-277.ebc` (NEL line ends) and
`danish-277-fb80.ebc` (80-byte records) were made from it with GNU iconv, not with this program,
so they are an independent check.

## Build

`dotnet publish EbcdicConvert.csproj -c Release -r win-x64` makes the single exe. It needs the .NET 11 SDK and the
Visual Studio C++ build tools.

## License

MIT, see [LICENSE](LICENSE). Components built into the exe: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
