using System.Text;

namespace EbcdicConvert;

/// <summary>The EBCDIC code pages that ship with .NET (System.Text.Encoding.CodePages).</summary>
static class CodePages
{
    // Windows numbers some IBM code pages differently (IBM 277 is Windows 20277), so accept both.
    static readonly Dictionary<int, int> IbmToWindows = new()
    {
        [273] = 20273, [277] = 20277, [278] = 20278, [280] = 20280, [284] = 20284, [285] = 20285,
        [290] = 20290, [297] = 20297, [420] = 20420, [423] = 20423, [424] = 20424, [838] = 20838,
        [871] = 20871, [880] = 20880, [905] = 20905, [924] = 20924, [1025] = 21025,
    };

    public static IEnumerable<EncodingInfo> All =>
        CodePagesEncodingProvider.Instance.GetEncodings()
            .Where(e => IsEbcdic(e.GetEncoding()))
            .OrderBy(e => IbmNumber(e.CodePage));

    public static int IbmNumber(int codePage) =>
        IbmToWindows.FirstOrDefault(p => p.Value == codePage, new(codePage, 0)).Key;

    /// <summary>Finds a code page by IBM number (277), Windows number (20277) or name (IBM277).</summary>
    public static Encoding Find(string nameOrNumber, bool lossy)
    {
        // Without explicit fallbacks .NET quietly substitutes characters that do not fit.
        EncoderFallback encoder = lossy ? new EncoderReplacementFallback("?") : EncoderFallback.ExceptionFallback;
        DecoderFallback decoder = lossy ? new DecoderReplacementFallback("\uFFFD") : DecoderFallback.ExceptionFallback;

        Encoding? found;
        try
        {
            found = int.TryParse(nameOrNumber, out var number)
                ? CodePagesEncodingProvider.Instance.GetEncoding(IbmToWindows.GetValueOrDefault(number, number), encoder, decoder)
                : CodePagesEncodingProvider.Instance.GetEncoding(nameOrNumber, encoder, decoder);
        }
        catch (ArgumentException)
        {
            found = null;
        }

        return found is not null && IsEbcdic(found)
            ? found
            : throw new ConversionException($"'{nameOrNumber}' is not an EBCDIC code page known to .NET. Run 'ebcdic list' to see them.");
    }

    static bool IsEbcdic(Encoding e) => e.IsSingleByte && e.GetBytes("A") is [0xC1];
}
