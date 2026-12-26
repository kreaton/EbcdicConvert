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

## Samples

`samples/danish.txt` is the UTF-8 original. `danish-277.ebc` (NEL line ends) and
`danish-277-fb80.ebc` (80-byte records) were made from it with GNU iconv, not with this program,
so they are an independent check.

## Build

`dotnet publish EbcdicConvert.csproj -c Release -r win-x64` makes the single exe. It needs the .NET 11 SDK and the
Visual Studio C++ build tools.

## License

MIT, see [LICENSE](LICENSE). Components built into the exe: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
