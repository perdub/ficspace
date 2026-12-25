using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;

namespace Ficspace.Security;

public sealed record PowChallenge(
    string Algorithm,
    string Salt,
    int Difficulty,
    int MemoryKb,
    int Iterations,
    int Parallelism,
    long ExpiresUnix,
    string Signature);

public sealed class PowOptions
{
    // Leading hex zeros required on the Argon2id hash (1 = avg ~16 attempts, memory-hard)
    public int Difficulty { get; set; } = 1;
    public int MemoryKb { get; set; } = 8192;   // 8 MB per hash attempt
    public int Iterations { get; set; } = 2;
    public int Parallelism { get; set; } = 1;
    public string? TurnstileSiteKey { get; set; }
    public string? TurnstileSecretKey { get; set; }
    public string SigningKey { get; set; } = "dev-ficspace-pow-signing-key-change-in-prod";
}

public interface IPowService
{
    PowChallenge CreateChallenge(RiskLevel riskLevel = RiskLevel.Low);
    bool Verify(string salt, int difficulty, int memoryKb, int iterations, int parallelism, long expiresUnix, string signature, string nonce);
    byte[] ComputeArgon2id(string salt, string nonce, int memoryKb, int iterations, int parallelism);
}

public sealed class PowService(PowOptions options) : IPowService
{
    public const string AlgorithmName = "argon2id";

    public PowChallenge CreateChallenge(RiskLevel riskLevel = RiskLevel.Low)
    {
        var baseDifficulty = Math.Clamp(options.Difficulty, 1, 4);
        var baseMemoryKb = Math.Clamp(options.MemoryKb, 1024, 65536);
        var baseIterations = Math.Clamp(options.Iterations, 1, 6);
        var parallelism = Math.Clamp(options.Parallelism, 1, 4);

        // Adaptive step-up: only escalate CPU/memory cost for suspicious requests
        var (difficulty, memoryKb, iterations) = riskLevel switch
        {
            RiskLevel.High => (Math.Min(4, baseDifficulty + 1), Math.Min(65536, baseMemoryKb * 4), Math.Min(6, baseIterations + 1)),
            RiskLevel.Medium => (baseDifficulty, Math.Min(65536, baseMemoryKb * 2), baseIterations),
            _ => (baseDifficulty, baseMemoryKb, baseIterations)
        };

        var salt = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
        var expires = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();
        var sig = Sign(salt, difficulty, memoryKb, iterations, parallelism, expires);
        return new PowChallenge(AlgorithmName, salt, difficulty, memoryKb, iterations, parallelism, expires, sig);
    }

    public bool Verify(string salt, int difficulty, int memoryKb, int iterations, int parallelism, long expiresUnix, string signature, string nonce)
    {
        if (string.IsNullOrWhiteSpace(salt) || string.IsNullOrWhiteSpace(signature) || string.IsNullOrWhiteSpace(nonce))
            return false;

        if (difficulty < Math.Clamp(options.Difficulty, 1, 4)
            || memoryKb < Math.Clamp(options.MemoryKb, 1024, 65536)
            || iterations < Math.Clamp(options.Iterations, 1, 6))
            return false;

        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > expiresUnix)
            return false;

        var expectedSig = Sign(salt, difficulty, memoryKb, iterations, parallelism, expiresUnix);
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expectedSig),
                Encoding.UTF8.GetBytes(signature)))
            return false;

        var hashHex = Convert.ToHexStringLower(ComputeArgon2id(salt, nonce, memoryKb, iterations, parallelism));
        for (var i = 0; i < difficulty; i++)
        {
            if (hashHex[i] != '0')
                return false;
        }

        return true;
    }

    public byte[] ComputeArgon2id(string salt, string nonce, int memoryKb, int iterations, int parallelism)
    {
        using var argon2 = new Argon2id(Encoding.UTF8.GetBytes(nonce))
        {
            Salt = Encoding.UTF8.GetBytes(salt),
            MemorySize = memoryKb,
            Iterations = iterations,
            DegreeOfParallelism = parallelism
        };
        return argon2.GetBytes(32);
    }

    private string Sign(string salt, int difficulty, int memoryKb, int iterations, int parallelism, long expiresUnix)
    {
        var key = Encoding.UTF8.GetBytes(options.SigningKey);
        var payload = Encoding.UTF8.GetBytes($"{AlgorithmName}|{salt}|{difficulty}|{memoryKb}|{iterations}|{parallelism}|{expiresUnix}");
        return Convert.ToHexStringLower(HMACSHA256.HashData(key, payload));
    }
}
