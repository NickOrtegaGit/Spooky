using Unity.Netcode;
using UnityEngine;

/// <summary>
/// A clock every client agrees on, for cosmetic effects that should look the
/// same for everyone — clouds over the moon, a lamp's flicker — without
/// replicating anything. NGO's server time where a session is running; local
/// time offline.
/// </summary>
public static class SharedClock
{
    public static float Now
    {
        get
        {
            var nm = NetworkManager.Singleton;
            return nm != null && nm.IsListening ? (float)nm.ServerTime.Time : Time.time;
        }
    }
}
