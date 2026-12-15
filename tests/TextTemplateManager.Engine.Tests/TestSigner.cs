using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TextTemplateManager.Engine.Profiles;

namespace TextTemplateManager.Engine.Tests;

/// <summary>Signs profile packages with a key made for the test run.</summary>
internal sealed class TestSigner(string keyId, bool mayRevokeKeys = false)
{
    private readonly ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public TrustedKey Key => new(keyId, Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()), mayRevokeKeys);

    public byte[] Sign(byte[] data) => key.SignData(data, HashAlgorithmName.SHA256);

    public Dictionary<string, byte[]> Files(string profileJson, params (string Path, string Content)[] more)
    {
        var files = more.Prepend((ProfilePackage.ProfileFile, profileJson)).ToDictionary(f => f.Item1, f => Encoding.UTF8.GetBytes(f.Item2));
        var profile = ProfileLoader.Parse(profileJson.TrimStart((char)0xFEFF));
        return WithManifest(files, JsonSerializer.Serialize(new
        {
            id = profile.Id,
            version = profile.Profile?.Version.ToString() ?? "1.0.0",
            files = files.ToDictionary(f => f.Key, f => Convert.ToHexStringLower(SHA256.HashData(f.Value))),
        }));
    }

    public Dictionary<string, byte[]> WithManifest(Dictionary<string, byte[]> files, string manifest)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(manifest);
        return new(files)
        {
            [ProfilePackage.ManifestFile] = bytes,
            [ProfilePackage.SignatureFile] = JsonSerializer.SerializeToUtf8Bytes(new { keyId, signature = Sign(bytes) }),
        };
    }

    public ProfilePackage Package(string profileJson, params (string Path, string Content)[] more) => new(Files(profileJson, more));
}
