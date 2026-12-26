using System.Buffers;
using System.Text;

namespace EbcdicConvert;

enum EbcdicNewline
{
    /// <summary>0x15, the usual z/OS and IBM i line end.</summary>
    Nel,
    /// <summary>0x25.</summary>
    Lf,
    /// <summary>0x0D 0x25.</summary>
    CrLf,
}

sealed class ConversionException(string message) : Exception(message);

/// <summary>
/// Streams files between single-byte EBCDIC and text, so file size does not matter.
/// Line ends are handled as bytes on the EBCDIC side, because .NET maps 0x15 and 0x25
/// to NEL/LF in most code pages but the other way round in 1047 and 924.
/// </summary>
static class Converter
{
    const int BlockSize = 64 * 1024;
    const byte Cr = 0x0D, Nel = 0x15, Lf = 0x25, Space = 0x40;

    static readonly SearchValues<byte> EbcdicLineEnds = SearchValues.Create(Cr, Nel, Lf);

    /// <summary>EBCDIC to text. Any of NEL, LF and CR+LF becomes <paramref name="newline"/>.</summary>
    /// <param name="raw">Translate every byte one to one and leave line ends alone.</param>
    public static void Decode(Stream input, TextWriter output, Encoding ebcdic, string newline, bool raw)
    {
        var bytes = new byte[BlockSize];
        var chars = new char[BlockSize];
        int kept = 0;
        long offset = 0;

        while (true)
        {
            int read = input.ReadAtLeast(bytes.AsSpan(kept), 1, throwOnEndOfStream: false);
            bool end = read == 0;
            int length = kept + read;

            // A CR at the end of the block may be the first half of a CR+LF.
            kept = !raw && !end && bytes[length - 1] == Cr ? 1 : 0;
            var block = bytes.AsSpan(0, length - kept);

            int start = 0, scan = 0;
            while (!raw && block[scan..].IndexOfAny(EbcdicLineEnds) is >= 0 and var hit)
            {
                int at = scan + hit;
                int size = 1;
                if (block[at] == Cr)
                {
                    if (at + 1 >= block.Length || block[at + 1] is not (Nel or Lf))
                    {
                        scan = at + 1; // a lone CR is data
                        continue;
                    }
                    size = 2;
                }
                Write(block[start..at], offset + start);
                output.Write(newline);
                start = scan = at + size;
            }
            Write(block[start..], offset + start);

            if (end)
                return;
            offset += block.Length;
            if (kept == 1)
                bytes[0] = Cr;
        }

        void Write(ReadOnlySpan<byte> part, long position) =>
            output.Write(chars.AsSpan(0, DecodeBytes(ebcdic, part, chars, position)));
    }

    /// <summary>Fixed-length records (RECFM=F/FB) to lines, without the padding spaces.</summary>
    public static void DecodeRecords(Stream input, TextWriter output, Encoding ebcdic, string newline, int recordLength)
    {
        var record = new byte[recordLength];
        var chars = new char[recordLength];

        for (long offset = 0; ; offset += recordLength)
        {
            int read = input.ReadAtLeast(record, recordLength, throwOnEndOfStream: false);
            if (read == 0)
                return;
            if (read < recordLength)
                throw new ConversionException(
                    $"The file is not a whole number of {recordLength}-byte records: {read} bytes are left over at offset {offset}.");

            var data = record.AsSpan().TrimEnd(Space);
            output.Write(chars.AsSpan(0, DecodeBytes(ebcdic, data, chars, offset)));
            output.Write(newline);
        }
    }

    /// <summary>Text to EBCDIC. CR+LF and LF become <paramref name="newline"/>; null keeps every character as it is.</summary>
    public static void Encode(TextReader input, Stream output, Encoding ebcdic, EbcdicNewline? newline)
    {
        byte[] lineEnd = newline switch
        {
            EbcdicNewline.Lf => [Lf],
            EbcdicNewline.CrLf => [Cr, Lf],
            _ => [Nel],
        };
        var chars = new char[BlockSize];
        var bytes = new byte[BlockSize];
        int kept = 0;
        long line = 1, column = 1;

        while (true)
        {
            int read = input.Read(chars, kept, chars.Length - kept);
            bool end = read == 0;
            int length = kept + read;

            // Do not split a CR+LF or a surrogate pair between two blocks.
            kept = !end && (chars[length - 1] == '\r' || char.IsHighSurrogate(chars[length - 1])) ? 1 : 0;
            char last = kept == 1 ? chars[length - 1] : default;
            ReadOnlySpan<char> block = chars.AsSpan(0, length - kept);

            while (block.IndexOf('\n') is >= 0 and var at)
            {
                if (newline is null)
                {
                    Write(block[..(at + 1)]);
                }
                else
                {
                    Write(at > 0 && block[at - 1] == '\r' ? block[..(at - 1)] : block[..at]);
                    output.Write(lineEnd);
                }
                block = block[(at + 1)..];
                line++;
                column = 1;
            }
            Write(block);

            if (end)
                return;
            chars[0] = last;
        }

        void Write(ReadOnlySpan<char> part)
        {
            output.Write(bytes.AsSpan(0, EncodeChars(ebcdic, part, bytes, line, column)));
            column += part.Length;
        }
    }

    /// <summary>Lines to fixed-length records, padded with spaces.</summary>
    public static void EncodeRecords(TextReader input, Stream output, Encoding ebcdic, int recordLength)
    {
        var record = new byte[recordLength];

        for (long line = 1; input.ReadLine() is { } text; line++)
        {
            if (text.Length > recordLength)
                throw new ConversionException($"Line {line} has {text.Length} characters and does not fit in a {recordLength}-byte record.");

            int written = EncodeChars(ebcdic, text, record, line, 1);
            record.AsSpan(written).Fill(Space);
            output.Write(record);
        }
    }

    static int DecodeBytes(Encoding ebcdic, ReadOnlySpan<byte> bytes, Span<char> chars, long offset)
    {
        try
        {
            return ebcdic.GetChars(bytes, chars);
        }
        catch (DecoderFallbackException ex)
        {
            throw new ConversionException(
                $"Byte 0x{Convert.ToHexString(ex.BytesUnknown ?? [])} near offset {offset + Math.Max(ex.Index, 0)} is not defined in {ebcdic.WebName}. Use --lossy to replace it.");
        }
    }

    static int EncodeChars(Encoding ebcdic, ReadOnlySpan<char> chars, Span<byte> bytes, long line, long column)
    {
        try
        {
            return ebcdic.GetBytes(chars, bytes);
        }
        catch (EncoderFallbackException ex)
        {
            var character = ex.CharUnknownHigh != 0
                ? new Rune(ex.CharUnknownHigh, ex.CharUnknownLow).ToString()
                : ex.CharUnknown.ToString();
            var codePoint = char.ConvertToUtf32(character, 0);
            var hint = character == "€" ? " Danish with the euro sign is code page 1142." : "";
            throw new ConversionException(
                $"Line {line}, column {column + ex.Index}: '{character}' (U+{codePoint:X4}) does not exist in {ebcdic.WebName}.{hint} Use --lossy to write '?' instead.");
        }
    }
}
