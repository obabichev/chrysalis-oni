using OniNextgen.Formats;
using OniNextgen.Tools;

try
{
    return Cli.Run(args, Console.Out);
}
catch (UsageException ex)
{
    Console.Error.WriteLine(ex.Message);
    Console.Error.WriteLine(Cli.Usage);
    return 1;
}
catch (OniFormatException ex)
{
    Console.Error.WriteLine($"format error: {ex.Message}");
    return 2;
}
catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(ex.Message);
    return 3;
}
