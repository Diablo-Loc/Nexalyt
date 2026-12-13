// Compiled both into the desktop and the independent Windows updater.
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Nexalyt.Desktop;
internal sealed class UpdateTicket
{
    internal const string PublicModulus = "rd/IIBG2p1v4v7qxj1WFrqTjqtlreywlWM+FqA0UGd62rPIxFuXplziHNxo/8RWr4T795eYBAEkGJkXv9zTuTNNyshvHFfZdaSTaCcQsSkZKFcS0+8BjdBGrUi1BXQu2c7ObqFruR3YaSGFeDIXgVJ4KJDM+K6IORuCs0wgW0N18PKktsq3RiDus20YFfAtrjl67ymXZdBuix89KWh1nNXXhl96Au0fqe443i1THu8AgJXDubhxKsu9Su+DevSsktb16g2osdZR3md8PlkpJPb+XObTGQqOL6002nsnSKxy1BZcfK/ntfJRRyrnuRFPga2gvX5o37QelWY0fvM1XtfGJlpjU4d3dnUN3P95PrmhBon/EzGZj8tW7pyOzDA5SdozSNganQdWRia44GEjl24z2qR8G/zO+Nv1k55SjWlsRl/fDTrLkM6EV8VYZwGU65DDlF/K3LJhqgi1n97fLADGkeyGx1z4zLVaOFsnjVzfNUO0tQanPyhhJamO0r85F";
    internal readonly string VersionText;
    internal readonly string Digest;
    internal readonly string ManifestDigest;
    internal readonly long Length;
    internal readonly string Encoded;

    private UpdateTicket(string[] fields, string encoded)
    {
        VersionText = fields[1];
        Digest = fields[2];
        ManifestDigest = fields[3];
        Length = long.Parse(fields[4], System.Globalization.CultureInfo.InvariantCulture);
        Encoded = encoded;
    }

    internal static UpdateTicket Verify(string encoded)
    {
        if (string.IsNullOrEmpty(encoded) || encoded.Length > 1024) { throw new InvalidDataException(); }
        var parts = encoded.Split('.');
        if (parts.Length != 2) { throw new InvalidDataException(); }
        var bytes = Convert.FromBase64String(parts[0]);
        var signature = Convert.FromBase64String(parts[1]);
        if (Convert.ToBase64String(bytes) != parts[0] || Convert.ToBase64String(signature) != parts[1])
        { throw new InvalidDataException(); }
        using (var rsa = RSA.Create())
        {
            rsa.ImportParameters(new RSAParameters { Modulus = Convert.FromBase64String(PublicModulus), Exponent = new byte[] { 1, 0, 1 } });
            if (!rsa.VerifyData(bytes, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
            { throw new InvalidDataException(); }
        }
        var body = Encoding.ASCII.GetString(bytes);
        if (!Regex.IsMatch(body, @"\ANexalyt-win-x64-stable-v1\|[1-9][0-9]{0,4}\.[0-9]{1,5}\.[0-9]{1,5}\|[A-F0-9]{64}\|[A-F0-9]{64}\|[1-9][0-9]{0,8}\z",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))) { throw new InvalidDataException(); }
        var ticket = new UpdateTicket(body.Split('|'), encoded);
        if (ticket.Length > 268435456 || new Version(ticket.VersionText).ToString() != ticket.VersionText)
        { throw new InvalidDataException(); }
        return ticket;
    }
}
