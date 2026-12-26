using System.CommandLine;
using System.Text;
using EbcdicConvert;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); // for --text-encoding windows-1252 and friends
Console.OutputEncoding = Encoding.UTF8;

var input = new Argument<FileInfo>("input") { Description = "The file to convert." }.AcceptExistingOnly();
var output = new Argument<FileInfo>("output") { Description = "The file to write." };
var codePage = new Option<string>("--codepage", "-c")
{
    Description = "EBCDIC code page: 277 is Danish/Norwegian, 1142 the same with € instead of ¤.",
    DefaultValueFactory = _ => "277",
};
var textEncoding = new Option<string>("--text-encoding", "-t")
{
    Description = "Encoding of the text side, such as windows-1252.",
    DefaultValueFactory = _ => "utf-8",
};
var recordLength = new Option<int?>("--record-length", "-r")
{
    Description = "The EBCDIC side has fixed-length records of this many bytes (such as 80) and no line ends.",
};
recordLength.Validators.Add(r =>
{
    if (r.GetValueOrDefault<int?>() is < 1)
        r.AddError("--record-length must be at least 1.");
});
var raw = new Option<bool>("--raw") { Description = "Translate one to one and leave line ends alone." };
var lossy = new Option<bool>("--lossy") { Description = "Replace what cannot be converted instead of stopping." };
var force = new Option<bool>("--force", "-f") { Description = "Overwrite the output file." };
var newline = new Option<EbcdicNewline>("--newline", "-n")
{
    Description = "EBCDIC line end to write: nel (0x15), lf (0x25) or crlf (0x0D25).",
    DefaultValueFactory = _ => EbcdicNewline.Nel,
};

var decode = new Command("decode", "EBCDIC to text (UTF-8).")
    { input, output, codePage, textEncoding, recordLength, raw, lossy, force };
decode.SetAction(args => Run(args, (source, target, ebcdic, text) =>
{
    using var writer = new StreamWriter(target, text, leaveOpen: true);
    if (args.GetValue(recordLength) is { } length)
        Converter.DecodeRecords(source, writer, ebcdic, Environment.NewLine, length);
    else
        Converter.Decode(source, writer, ebcdic, Environment.NewLine, args.GetValue(raw));
}));

var encode = new Command("encode", "Text (UTF-8) to EBCDIC.")
    { input, output, codePage, textEncoding, recordLength, newline, raw, lossy, force };
encode.SetAction(args => Run(args, (source, target, ebcdic, text) =>
{
    using var reader = new StreamReader(source, text, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
    if (args.GetValue(recordLength) is { } length)
        Converter.EncodeRecords(reader, target, ebcdic, length);
    else
        Converter.Encode(reader, target, ebcdic, args.GetValue(raw) ? null : args.GetValue(newline));
}));

foreach (var command in new[] { decode, encode })
{
    command.Validators.Add(r =>
    {
        if (r.GetValue(raw) && r.GetResult(recordLength) is not null)
            r.AddError("--raw and --record-length cannot be combined.");
    });
}

var list = new Command("list", "List the EBCDIC code pages.");
list.SetAction(_ =>
{
    foreach (var page in CodePages.All)
        Console.WriteLine($"{CodePages.IbmNumber(page.CodePage),6}  {page.DisplayName}");
});

return new RootCommand("Converts files between EBCDIC and UTF-8.") { decode, encode, list }.Parse(args).Invoke();

int Run(ParseResult args, Action<Stream, Stream, Encoding, Encoding> convert)
{
    var source = args.GetRequiredValue(input);
    var target = args.GetRequiredValue(output);
    var temp = $"{target.FullName}.{Guid.NewGuid():N}.tmp";
    try
    {
        var ebcdic = CodePages.Find(args.GetRequiredValue(codePage), args.GetValue(lossy));
        var text = FindTextEncoding(args.GetRequiredValue(textEncoding), args.GetValue(lossy));

        if (target.Exists && !args.GetValue(force))
            throw new ConversionException($"{target.FullName} already exists. Use --force to overwrite it.");

        // Write next to the target and rename, so a failed conversion never leaves half a file.
        using (var from = source.OpenRead())
        using (var to = File.Create(temp))
            convert(from, to, ebcdic, text);
        File.Move(temp, target.FullName, overwrite: args.GetValue(force));

        Console.WriteLine($"{source.Name} ({source.Length:N0} bytes) -> {target.FullName} ({new FileInfo(target.FullName).Length:N0} bytes), {ebcdic.WebName}");
        return 0;
    }
    catch (DecoderFallbackException)
    {
        Console.Error.WriteLine($"{source.Name} is not valid {args.GetValue(textEncoding)}. Give the right --text-encoding (windows-1252 is common for older Danish files).");
    }
    catch (EncoderFallbackException)
    {
        Console.Error.WriteLine($"{source.Name} has characters that do not exist in {args.GetValue(textEncoding)}. Use utf-8, or --lossy.");
    }
    catch (Exception ex) when (ex is ConversionException or IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine(ex.Message);
    }
    File.Delete(temp);
    return 1;
}

static Encoding FindTextEncoding(string name, bool lossy)
{
    if (name.Equals("utf-8", StringComparison.OrdinalIgnoreCase) || name.Equals("utf8", StringComparison.OrdinalIgnoreCase))
        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: !lossy);
    try
    {
        return lossy
            ? Encoding.GetEncoding(name)
            : Encoding.GetEncoding(name, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    }
    catch (ArgumentException)
    {
        throw new ConversionException($"Unknown text encoding '{name}'.");
    }
}
