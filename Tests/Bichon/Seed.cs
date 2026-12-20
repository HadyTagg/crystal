// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;

// Hash the exact checkout, including legacy script line endings. No live saves.
internal static class Seed
{
    public static void Verify(string root)
    {
        Check(Hash(Path.Combine(root, "Server.MirDB")), "37358b0d95eafe458b060c1db2ebc0524757fe524fb93125ccb98d9b4a8ef78b", "Server.MirDB");
        Check(Tree("Configs"), "f542c14804f8832a483375d6c941f53774c88a609a3d456ca6951c1f9b4d3155", "Configs");
        Check(Tree("Maps"), "b262ff88ec219de9aa32e94e60a12134168c6ad4938ba20f2f31834c91f64200", "Maps");
        Check(Tree("Envir"), "405cdd5c0eccde91bff02ee4c56dfe0c36497e50794132de7860f17bbc03d083", "Envir");
        Console.WriteLine("Bundled Jev database, settings, maps and environment verified.");

        string Tree(string directory)
        {
            var files = Directory.EnumerateFiles(Path.Combine(root, directory), "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/')).Order(StringComparer.Ordinal);
            using var result = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var name in files)
                result.AppendData(Encoding.UTF8.GetBytes($"{Hash(Path.Combine(root, name))}  {name}\n"));
            return Convert.ToHexString(result.GetHashAndReset()).ToLowerInvariant();
        }
    }

    private static string Hash(string path)
    {
        using var file = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
    }

    private static void Check(string actual, string expected, string name)
    {
        if (actual != expected)
            throw new InvalidDataException($"Jev/{name} differs from the reviewed seed ({actual}). Check local edits and line endings.");
    }
}
