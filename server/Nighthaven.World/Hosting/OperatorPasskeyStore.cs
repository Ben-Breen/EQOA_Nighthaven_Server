using System.Text.Json;
using Microsoft.AspNetCore.Identity;

namespace Nighthaven.World.Hosting;

internal sealed record PasskeyOperator(string Id);

internal sealed class OperatorPasskeyStore(OperatorPasskeyData data) : IUserPasskeyStore<PasskeyOperator>
{
    public Task<string> GetUserIdAsync(PasskeyOperator user, CancellationToken token) => Task.FromResult(user.Id);
    public Task<string?> GetUserNameAsync(PasskeyOperator user, CancellationToken token) => Task.FromResult<string?>(user.Id);
    public Task<string?> GetNormalizedUserNameAsync(PasskeyOperator user, CancellationToken token) => Task.FromResult<string?>(user.Id);
    public Task<PasskeyOperator?> FindByIdAsync(string id, CancellationToken token) => Task.FromResult<PasskeyOperator?>(new(id));
    public Task<PasskeyOperator?> FindByNameAsync(string name, CancellationToken token) => FindByIdAsync(name, token);
    public Task SetUserNameAsync(PasskeyOperator user, string? name, CancellationToken token) => throw Unsupported();
    public Task SetNormalizedUserNameAsync(PasskeyOperator user, string? name, CancellationToken token) => throw Unsupported();
    public Task<IdentityResult> CreateAsync(PasskeyOperator user, CancellationToken token) => throw Unsupported();
    public Task<IdentityResult> UpdateAsync(PasskeyOperator user, CancellationToken token) => throw Unsupported();
    public Task<IdentityResult> DeleteAsync(PasskeyOperator user, CancellationToken token) => throw Unsupported();

    public Task<IList<UserPasskeyInfo>> GetPasskeysAsync(PasskeyOperator user, CancellationToken token) =>
        Task.FromResult<IList<UserPasskeyInfo>>(data.List(user.Id));

    public Task<PasskeyOperator?> FindByPasskeyIdAsync(byte[] credentialId, CancellationToken token) =>
        Task.FromResult(data.FindOwner(credentialId) is { } id ? new PasskeyOperator(id) : null);

    public Task<UserPasskeyInfo?> FindPasskeyAsync(PasskeyOperator user, byte[] credentialId, CancellationToken token) =>
        Task.FromResult(data.List(user.Id).SingleOrDefault(passkey => passkey.CredentialId.AsSpan().SequenceEqual(credentialId)));

    public Task AddOrUpdatePasskeyAsync(PasskeyOperator user, UserPasskeyInfo passkey, CancellationToken token) => throw Unsupported();
    public Task RemovePasskeyAsync(PasskeyOperator user, byte[] credentialId, CancellationToken token) => throw Unsupported();
    public void Dispose() { }
    private static NotSupportedException Unsupported() => new("Operator certificates are managed in YAML; passkey writes use the enrollment endpoint.");
}

internal sealed class OperatorPasskeyData
{
    private const int MaxFileSize = 512 * 1024;
    private const int MaxCredentials = 256;
    private const int MaxPerOperator = 1;
    private readonly object gate = new();
    private readonly string path;
    private Credential[] entries;

    public OperatorPasskeyData(string path)
    {
        this.path = path;
        try
        {
            if (!File.Exists(path))
            {
                entries = [];
                return;
            }
            var file = new FileInfo(path);
            OperatorPrivateFile.Ensure(file);
            using var stream = file.OpenRead();
            if (stream.Length > MaxFileSize)
            {
                throw new InvalidDataException();
            }
            var store = JsonSerializer.Deserialize<Document>(stream);
            if (store is not { Version: 1, Credentials.Length: <= MaxCredentials } ||
                store.Credentials.Any(entry => entry?.Owner is not { Length: 64 } owner || !owner.All(char.IsAsciiHexDigitUpper) ||
                    entry.Passkey is not { CredentialId.Length: > 0 and <= 1024, PublicKey.Length: > 0, IsUserVerified: true }) ||
                store.Credentials.GroupBy(entry => Convert.ToHexString(entry.Passkey.CredentialId)).Any(group => group.Count() != 1) ||
                store.Credentials.GroupBy(entry => entry.Owner).Any(group => group.Count() > MaxPerOperator))
            {
                throw new InvalidDataException();
            }
            entries = store.Credentials;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException or JsonException or ArgumentException)
        {
            throw new DevelopmentHostException("The operator passkey store is unreadable or invalid.");
        }
    }

    public UserPasskeyInfo[] List(string owner)
    {
        lock (gate)
        {
            return entries.Where(entry => entry.Owner == owner).Select(entry => Clone(entry.Passkey)).ToArray();
        }
    }

    public bool IsRegistered(string owner)
    {
        lock (gate) { return entries.Any(entry => entry.Owner == owner); }
    }

    public string? FindOwner(byte[] credential)
    {
        lock (gate)
        {
            return entries.FirstOrDefault(entry => entry.Passkey.CredentialId.AsSpan().SequenceEqual(credential))?.Owner;
        }
    }

    public bool Save(string owner, UserPasskeyInfo passkey, bool registration)
    {
        lock (gate)
        {
            if (passkey.CredentialId.Length is < 1 or > 1024 || !passkey.IsUserVerified)
            {
                return false;
            }
            var index = Array.FindIndex(entries, entry => entry.Passkey.CredentialId.AsSpan().SequenceEqual(passkey.CredentialId));
            Credential[] next;
            if (registration)
            {
                if (index >= 0 || entries.Length >= MaxCredentials || entries.Count(entry => entry.Owner == owner) >= MaxPerOperator)
                {
                    return false;
                }
                next = [.. entries, new Credential(owner, Clone(passkey))];
            }
            else
            {
                if (index < 0 || entries[index].Owner != owner)
                {
                    return false;
                }
                var previous = entries[index].Passkey.SignCount;
                if ((previous != 0 || passkey.SignCount != 0) && passkey.SignCount <= previous)
                {
                    return false;
                }
                next = (Credential[])entries.Clone();
                next[index] = new Credential(owner, Clone(passkey));
            }

            var bytes = JsonSerializer.SerializeToUtf8Bytes(new Document(1, next));
            if (bytes.Length > MaxFileSize)
            {
                return false;
            }

            var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                using (var file = OperatorPrivateFile.Create(new FileInfo(temporary)))
                {
                    file.Write(bytes);
                    file.Flush(flushToDisk: true);
                }
                File.Move(temporary, path, overwrite: true);
                entries = next;
                return true;
            }
            finally
            {
                File.Delete(temporary);
            }
        }
    }

    private static UserPasskeyInfo Clone(UserPasskeyInfo passkey) => new(passkey.CredentialId.ToArray(), passkey.PublicKey.ToArray(),
        passkey.CreatedAt, passkey.SignCount, passkey.Transports?.ToArray(), passkey.IsUserVerified, passkey.IsBackupEligible,
        passkey.IsBackedUp, passkey.AttestationObject.ToArray(), passkey.ClientDataJson.ToArray());

    private sealed record Credential(string Owner, UserPasskeyInfo Passkey);
    private sealed record Document(int Version, Credential[] Credentials);
}
