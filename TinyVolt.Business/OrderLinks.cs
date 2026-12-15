using System.Security.Cryptography;
using System.Text;

namespace TinyVolt.Business;

// A private link per order (/o/{orderNumber}?k={key}) lets a guest open the order
// on any device without an account. The key is an HMAC of the order number, so
// nothing is stored in the database. Changing Jwt:Key makes old links stop working.
public class OrderLinks
{
    private readonly byte[] _secret;

    public OrderLinks(JwtSettings jwt)
    {
        _secret = SHA256.HashData(Encoding.UTF8.GetBytes("order-link:" + jwt.Key));
    }

    public string Sign(string orderNumber)
    {
        var mac = HMACSHA256.HashData(_secret, Encoding.UTF8.GetBytes(orderNumber.Trim().ToUpperInvariant()));

        // 16 bytes (128 bits) is plenty against guessing; base64url keeps the link short.
        return Convert.ToBase64String(mac, 0, 16).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    // The secret Mapit sends in x-api-key with every webhook. Made from the same server
    // key, so nothing new is stored; the admin copies it from the board into Mapit.
    public string MapitWebhookKey()
    {
        var mac = HMACSHA256.HashData(_secret, Encoding.UTF8.GetBytes("mapit-webhook"));
        return Convert.ToBase64String(mac, 0, 24).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public bool VerifyMapitWebhook(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(MapitWebhookKey()),
            Encoding.ASCII.GetBytes(key.Trim()));
    }

    public bool Verify(string orderNumber, string? key)
    {
        if (string.IsNullOrWhiteSpace(orderNumber) || string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        var expected = Encoding.ASCII.GetBytes(Sign(orderNumber));
        var given = Encoding.ASCII.GetBytes(key.Trim());

        return CryptographicOperations.FixedTimeEquals(expected, given);
    }
}
