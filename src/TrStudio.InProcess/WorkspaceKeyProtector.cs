using System.Security.Cryptography;
using TrStudio.Engine.Infrastructure.Security;

namespace TrStudio.InProcess;

/// <summary>
/// The unlock key of a test workspace, in a file of that workspace (REQ-NFR-026). A check has no real key to protect, and it must neither read nor
/// make the Keychain item that the owner's own library uses.
/// </summary>
/// <param name="aFolder">The workspace.</param>
public sealed class WorkspaceKeyProtector(string aFolder) : IKeyProtector
{
    private readonly Lock objGate = new();
    private byte[]? objKey;

    /// <inheritdoc />
    public string Description => "a file in this test workspace";

    /// <inheritdoc />
    public byte[] GetOrCreateDataKey()
    {
        lock (objGate)
        {
            if (objKey is not null)
            {
                return objKey;
            }

            var vPath = Path.Combine(aFolder, "keys", "unlock.key");
            if (File.Exists(vPath))
            {
                return objKey = File.ReadAllBytes(vPath);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(vPath)!);
            var vKey = RandomNumberGenerator.GetBytes(32);
            var vOptions = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows())
            {
                vOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (var vFile = new FileStream(vPath, vOptions))
            {
                vFile.Write(vKey);
            }

            return objKey = vKey;
        }
    }
}
