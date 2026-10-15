using System;
using System.Text;
using UnityEngine;

/// <summary>
/// What a client says about itself when asking to connect: its name and
/// skin. Rides in NetworkConfig.ConnectionData, so the server knows who you
/// are before you are even approved — your seat is filled with the right
/// name the moment you appear, with no follow-up RPC.
///
/// The server never trusts it as sent: the name is sanitized again and a
/// payload that does not parse still gets a seat, just as "Employee".
/// </summary>
[Serializable]
public struct ConnectionPayload
{
    public const string DefaultName = "Employee";

    // Far more than a 12-character name and an index need; anything bigger
    // is not from this game.
    private const int MaxBytes = 256;

    public string name;
    public int skin;

    public static byte[] Encode(string name, int skin)
    {
        var payload = new ConnectionPayload { name = name, skin = skin };
        return Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload));
    }

    public static ConnectionPayload Decode(byte[] bytes)
    {
        var payload = new ConnectionPayload { name = DefaultName, skin = 0 };
        if (bytes == null || bytes.Length == 0 || bytes.Length > MaxBytes) return payload;

        try
        {
            payload = JsonUtility.FromJson<ConnectionPayload>(Encoding.UTF8.GetString(bytes));
        }
        catch (Exception)
        {
            return new ConnectionPayload { name = DefaultName, skin = 0 };
        }

        payload.name = PlayerProfile.Sanitize(payload.name);
        if (string.IsNullOrEmpty(payload.name)) payload.name = DefaultName;
        return payload;
    }
}
