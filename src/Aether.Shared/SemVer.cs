using System;

namespace Aether.Shared
{
    /// <summary>major.minor.patch with an optional -prerelease tag. A prerelease sorts before its release.</summary>
    public readonly struct SemVer : IComparable<SemVer>, IEquatable<SemVer>
    {
        public int Major { get; }
        public int Minor { get; }
        public int Patch { get; }
        public string Prerelease { get; }

        public SemVer(int major, int minor, int patch, string prerelease = "")
        {
            Major = major; Minor = minor; Patch = patch; Prerelease = prerelease ?? "";
        }

        public static bool TryParse(string? text, out SemVer version)
        {
            version = default;
            if (string.IsNullOrWhiteSpace(text)) return false;
            var s = text!.Trim();
            if (s[0] == 'v' || s[0] == 'V') s = s.Substring(1);
            var plus = s.IndexOf('+');
            if (plus >= 0) s = s.Substring(0, plus);
            var pre = "";
            var dash = s.IndexOf('-');
            if (dash >= 0) { pre = s.Substring(dash + 1); s = s.Substring(0, dash); }
            var parts = s.Split('.');
            if (parts.Length != 3) return false;
            if (!Num(parts[0], out var a) || !Num(parts[1], out var b) || !Num(parts[2], out var c)) return false;
            version = new SemVer(a, b, c, pre);
            return true;
        }

        private static bool Num(string s, out int n)
        {
            n = 0;
            if (s.Length == 0) return false;
            foreach (var ch in s) if (ch < '0' || ch > '9') return false;
            return int.TryParse(s, out n);
        }

        public int CompareTo(SemVer other)
        {
            var c = Major.CompareTo(other.Major); if (c != 0) return c;
            c = Minor.CompareTo(other.Minor); if (c != 0) return c;
            c = Patch.CompareTo(other.Patch); if (c != 0) return c;
            var mine = Prerelease ?? ""; var theirs = other.Prerelease ?? "";
            if (mine.Length == 0 && theirs.Length == 0) return 0;
            if (mine.Length == 0) return 1;
            if (theirs.Length == 0) return -1;
            return string.CompareOrdinal(mine, theirs);
        }

        public bool Equals(SemVer other) => CompareTo(other) == 0;
        public override bool Equals(object? obj) => obj is SemVer v && Equals(v);
        public override int GetHashCode() => (Major * 397 ^ Minor) * 397 ^ Patch ^ (Prerelease ?? "").GetHashCode();
        public override string ToString() => string.IsNullOrEmpty(Prerelease) ? $"{Major}.{Minor}.{Patch}" : $"{Major}.{Minor}.{Patch}-{Prerelease}";
        public static bool operator <(SemVer a, SemVer b) => a.CompareTo(b) < 0;
        public static bool operator >(SemVer a, SemVer b) => a.CompareTo(b) > 0;
        public static bool operator <=(SemVer a, SemVer b) => a.CompareTo(b) <= 0;
        public static bool operator >=(SemVer a, SemVer b) => a.CompareTo(b) >= 0;
        public static bool operator ==(SemVer a, SemVer b) => a.Equals(b);
        public static bool operator !=(SemVer a, SemVer b) => !a.Equals(b);
    }
}
