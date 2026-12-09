using System;
using UnityEngine;

/// <summary>
/// Receives the deep links Uniandes' Plataforma opens the app with: {scheme}://play?token=TOKEN, where the scheme is
/// the one of this app (AppFlavor.deepLinkScheme: miniseljuegos or miniselhistorias).
/// It only keeps the token and announces it; redeeming it is someone else's job.
/// </summary>
public static class PlataformaDeepLink
{
    public const string PlayAction = "play";
    public const string TokenParameter = "token";

    /// <summary>The token of the last valid link that hasn't been taken yet (null if none).</summary>
    public static string PendingToken { get; private set; }

    /// <summary>Raised with the token every time a valid link arrives, with the app closed or already open.</summary>
    public static event Action<string> LaunchRequested;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init()
    {
        PendingToken = null;
        Application.deepLinkActivated -= Receive;
        Application.deepLinkActivated += Receive;
        //Opened by the link with the app closed: Unity keeps the URL here
        if (!string.IsNullOrEmpty(Application.absoluteURL)) Receive(Application.absoluteURL);
    }

    /// <summary>Handles a link; links that aren't a valid launch for this app are ignored (and logged).</summary>
    public static void Receive(string url)
    {
        var scheme = AppFlavor.Current.deepLinkScheme;
        if (!TryGetToken(url, scheme, out var token))
        {
            Debug.LogWarning($"Plataforma: ignored link, not a launch for {scheme}");
            return;
        }
        PendingToken = token;
        Debug.Log("Plataforma: launch link received");
        LaunchRequested?.Invoke(token);
    }

    /// <summary>Returns the pending token and forgets it, so a launch is processed only once.</summary>
    public static string TakePendingToken()
    {
        var token = PendingToken;
        PendingToken = null;
        return token;
    }

    /// <summary>True when url is {scheme}://play?token=... with a non-empty token. Scheme and action ignore case.</summary>
    public static bool TryGetToken(string url, string scheme, out string token)
    {
        token = null;
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(scheme)) return false;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, scheme, StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.Equals(uri.Host, PlayAction, StringComparison.OrdinalIgnoreCase)) return false;
        if (uri.AbsolutePath != "/" && uri.AbsolutePath != string.Empty) return false;

        var query = uri.Query.TrimStart('?');
        foreach (var pair in query.Split('&'))
        {
            var separator = pair.IndexOf('=');
            if (separator <= 0) continue;
            if (!string.Equals(pair.Substring(0, separator), TokenParameter, StringComparison.Ordinal)) continue;
            //Percent-decoding only gives back the characters the link had to escape; '+' is kept as it is
            var value = Uri.UnescapeDataString(pair.Substring(separator + 1));
            if (string.IsNullOrWhiteSpace(value)) return false;
            token = value;
            return true;
        }
        return false;
    }

#if UNITY_EDITOR
    /// <summary>For tests: forgets any pending launch.</summary>
    public static void ResetForTests() => PendingToken = null;
#endif
}
