using Rpms.Contracts.Auth;

namespace Rpms.Wpf.Api;

/// <summary>The signed-in session. The JWT lives in memory only and is never written to disk (SRS 4.1).</summary>
public sealed class SessionStore
{
    public string? Token { get; private set; }

    public CurrentUserResponse? User { get; private set; }

    /// <summary>Raised once when the API rejects the current token (expired or revoked).</summary>
    public event EventHandler? Expired;

    public void Start(string token, CurrentUserResponse user)
    {
        Token = token;
        User = user;
    }

    public void Clear()
    {
        Token = null;
        User = null;
    }

    /// <summary>
    /// Ends the session if <paramref name="rejectedToken"/> is still the current one, so late 401 answers to
    /// requests of an earlier session do not sign the user out again.
    /// </summary>
    public void Expire(string rejectedToken)
    {
        if (Token != rejectedToken)
        {
            return;
        }

        Clear();
        Expired?.Invoke(this, EventArgs.Empty);
    }
}
