using System.Security.Cryptography;

namespace Server.MirEnvir;

internal static partial class BichonPatches
{
    private const string StockPlayerRoot = "e008fc6e5e12cff7bdaacec530193a00d20d1ab9857b3288a140edc6f4c71107";
    private const string StockLogin = "a7ba1a69d6bb39fb18be67bc1f9f8566b609b4b24b32cdbf78b9e2fc30a3f467";
    private const string StockR001 = "8c1a1cbd60dbf14921105307d28770079007c91e79efbf3c8bd4076cba80e564";
    private const string LoginScript = @"SystemScripts\00Default\Login.txt";
    private const string R001Script = @"SystemScripts\00Default\Login\r001.txt";
    private const string R001Include = "#INCLUDE [" + R001Script + "] @Main";

    internal static bool IsStockDefaultPlayerRoot(string path) =>
        SameScriptPath(path, Path.Combine(Settings.NPCPath, "00Default.txt")) &&
        FileMatches(path, StockPlayerRoot);

    // Only the stock automatic player-login insert is affected. The files
    // remain intact and the R001 script can still be used by explicit routes.
    internal static List<string> ReadDefaultPlayerInsert(string path)
    {
        if (!SameScriptPath(path, Path.Combine(Settings.EnvirPath, LoginScript.Replace('\\', '/'))))
            return ReadNpcDependency(path);

        var bytes = File.ReadAllBytes(path);
        var lines = ReadLines(new MemoryStream(bytes));
        if (Matches(SHA256.HashData(bytes), StockLogin) &&
            FileMatches(Path.Combine(Settings.EnvirPath, R001Script.Replace('\\', '/')), StockR001))
            lines.Remove(R001Include);

        return lines;
    }

    private static bool SameScriptPath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static bool FileMatches(string path, string sha) =>
        File.Exists(path) && Matches(SHA256.HashData(File.ReadAllBytes(path)), sha);
}
