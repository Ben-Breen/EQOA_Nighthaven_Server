using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;

namespace Nighthaven.Accounts;

public static class Argon2idPassword
{
    private const int MemoryKiB = 19456;
    private const int Iterations = 2;
    private const int Parallelism = 1;
    private const int SaltBytes = 16;
    private const int DigestBytes = 32;
    private const int EncodedSaltLength = 22;
    private const int EncodedDigestLength = 43;
    private const int MaxPasswordLength = 128;
    private const string Prefix = "$argon2id$v=19$m=19456,t=2,p=1$";
    internal const string DummyVerifier = Prefix +
        "AAAAAAAAAAAAAAAAAAAAAA$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static string Hash(ReadOnlySpan<char> password)
    {
        if (!ValidLength(password))
        {
            throw new ArgumentException("The password must be between 1 and 128 UTF-16 code units.", nameof(password));
        }

        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var digest = Derive(password, salt);
        try
        {
            return $"{Prefix}{Encode(salt)}${Encode(digest)}";
        }
        finally
        {
            CryptographicOperations.ZeroMemory(digest);
        }
    }

    public static bool IsSupported(string? verifier)
    {
        Span<byte> salt = stackalloc byte[SaltBytes];
        Span<byte> expected = stackalloc byte[DigestBytes];
        try
        {
            return TryDecodeVerifier(verifier.AsSpan(), salt, expected);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(expected);
        }
    }

    public static bool Verify(ReadOnlySpan<char> password, string? verifier)
    {
        if (!ValidLength(password))
        {
            return false;
        }

        var salt = new byte[SaltBytes];
        Span<byte> expected = stackalloc byte[DigestBytes];
        byte[]? digest = null;
        try
        {
            if (!TryDecodeVerifier(verifier.AsSpan(), salt, expected))
            {
                return false;
            }

            digest = Derive(password, salt);
            return CryptographicOperations.FixedTimeEquals(digest, expected);
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(expected);
            if (digest is not null)
            {
                CryptographicOperations.ZeroMemory(digest);
            }
        }
    }

    private static bool ValidLength(ReadOnlySpan<char> password) => password.Length is > 0 and <= MaxPasswordLength;

    private static bool TryDecodeVerifier(ReadOnlySpan<char> verifier, Span<byte> salt, Span<byte> digest)
    {
        // Limit both stored format and work factors to the deployed profile.
        var separator = Prefix.Length + EncodedSaltLength;
        return verifier.Length == separator + 1 + EncodedDigestLength &&
            verifier.StartsWith(Prefix, StringComparison.Ordinal) &&
            verifier[separator] == '$' &&
            TryDecodeExact(verifier[Prefix.Length..separator], salt) &&
            TryDecodeExact(verifier[(separator + 1)..], digest);
    }

    private static bool TryDecodeExact(ReadOnlySpan<char> encoded, Span<byte> destination)
    {
        // The encoded salt and digest fit in at most 44 Base64 characters with padding.
        Span<char> buffer = stackalloc char[44];
        var padded = buffer[..((encoded.Length + 3) / 4 * 4)];
        try
        {
            encoded.CopyTo(padded);
            padded[encoded.Length..].Fill('=');
            return Convert.TryFromBase64Chars(padded, destination, out var written) &&
                written == destination.Length &&
                Convert.TryToBase64Chars(destination, padded, out _) &&
                padded[..encoded.Length].SequenceEqual(encoded);
        }
        finally
        {
            buffer.Clear();
        }
    }

    private static byte[] Derive(ReadOnlySpan<char> password, byte[] salt)
    {
        var bytes = new byte[Utf8.GetByteCount(password)];
        try
        {
            Utf8.GetBytes(password, bytes);
            using var argon2 = new Argon2id(bytes)
            {
                Salt = salt,
                MemorySize = MemoryKiB,
                Iterations = Iterations,
                DegreeOfParallelism = Parallelism
            };
            return argon2.GetBytes(DigestBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private static string Encode(byte[] value) => Convert.ToBase64String(value).TrimEnd('=');
}
