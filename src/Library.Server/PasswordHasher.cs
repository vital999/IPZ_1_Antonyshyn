using System.Security.Cryptography;
using System.Text;

namespace Library.Server;

/// <summary>Пароль зберігається лише як PBKDF2-SHA256 із випадковою сіллю.</summary>
public static class PasswordHasher
{
    private const int Iterations = 100_000;
    private const int SaltSize = 16;
    private const int HashSize = 32;

    public static (string Hash, string Salt) Hash(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        return (Convert.ToHexString(Derive(password, salt)), Convert.ToHexString(salt));
    }

    public static bool Verify(string password, string hashHex, string saltHex)
    {
        byte[] expected = Convert.FromHexString(hashHex);
        byte[] actual = Derive(password, Convert.FromHexString(saltHex));
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    private static byte[] Derive(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, Iterations, HashAlgorithmName.SHA256, HashSize);
}
