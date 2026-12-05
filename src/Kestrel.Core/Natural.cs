namespace Kestrel.Core;

/// <summary>Names compared the way Explorer does: "pic 2" before "pic 10", capitals ignored.</summary>
public sealed class NaturalComparer : IComparer<string>
{
    public static readonly NaturalComparer Instance = new();

    public int Compare(string? a, string? b)
    {
        if (ReferenceEquals(a, b)) return 0;
        if (a is null) return -1;
        if (b is null) return 1;
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            char ca = a[i], cb = b[j];
            if (char.IsDigit(ca) && char.IsDigit(cb))
            {
                int si = i, sj = j;
                while (si < a.Length && a[si] == '0') si++;
                while (sj < b.Length && b[sj] == '0') sj++;
                int ei = si, ej = sj;
                while (ei < a.Length && char.IsDigit(a[ei])) ei++;
                while (ej < b.Length && char.IsDigit(b[ej])) ej++;
                int la = ei - si, lb = ej - sj;
                if (la != lb) return la.CompareTo(lb);
                for (int k = 0; k < la; k++) if (a[si + k] != b[sj + k]) return a[si + k].CompareTo(b[sj + k]);
                i = ei; j = ej;
                continue;
            }
            int c = char.ToUpperInvariant(ca).CompareTo(char.ToUpperInvariant(cb));
            if (c != 0) return c;
            i++; j++;
        }
        int r = (a.Length - i).CompareTo(b.Length - j);
        return r != 0 ? r : string.CompareOrdinal(a, b);
    }
}
