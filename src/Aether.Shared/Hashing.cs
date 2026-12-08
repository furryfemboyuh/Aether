using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Aether.Shared
{
    public static class Hashing
    {
        /// <summary>Lower-case hex SHA-256 of a file.</summary>
        public static string Sha256File(string path)
        {
            using var stream = File.OpenRead(path);
            using var sha = SHA256.Create();
            var hash = sha.ComputeHash(stream);
            var sb = new StringBuilder(hash.Length * 2);
            foreach (var b in hash) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }
}
