namespace GrabSHell.Core.Updates;

/// <summary>Public half of the key that signs the update file, see tools/sign-update.sh.</summary>
internal static class UpdatePublicKey
{
    public const string Pem = """
        -----BEGIN PUBLIC KEY-----
        MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEuVlzxy7cxOvUyivhAFu3hFGpmp6W
        NP7hagGa/jO/CoyPtMuLW3hPd1RcKaUEY1lEfPOGPZkc8EfsR055jzpMmw==
        -----END PUBLIC KEY-----
        """;
}
