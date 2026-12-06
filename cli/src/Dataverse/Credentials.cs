using Azure.Core;
using Azure.Identity;

namespace Bracecast.Cli.Dataverse;

/// <summary>A token for an environment's Dataverse Web API.</summary>
public interface ITokenSource
{
    Task<string> GetAsync(Uri environment, CancellationToken cancel);
}

/// <summary>Raised when no credential is configured or a sign-in fails: exit code 2. The message never holds a secret.</summary>
public sealed class AuthException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// A service principal from environment variables, or an interactive sign-in: secrets are never arguments and never
/// printed. BRC_TENANT_ID and BRC_CLIENT_ID, then BRC_CLIENT_SECRET, or BRC_CLIENT_CERTIFICATE (a .pfx or .pem path)
/// with optional BRC_CLIENT_CERTIFICATE_PASSWORD. BRC_AZURE_CLI=1 takes the Azure CLI's sign-in instead, which is how a
/// pipeline uses workload identity federation (GitHub OIDC through azure/login, an Azure DevOps service connection
/// through AzureCLI@2) with no secret at all. --login signs in in the browser.
/// </summary>
public sealed class Credentials(TokenCredential credential) : ITokenSource
{
    public static Credentials FromEnvironment(bool interactive, Func<string, string?>? env = null)
    {
        env ??= Environment.GetEnvironmentVariable;
        string? Get(string name) => env(name) is { Length: > 0 } v ? v : null;
        if (interactive) return new Credentials(new InteractiveBrowserCredential(new InteractiveBrowserCredentialOptions { TenantId = Get("BRC_TENANT_ID") }));
        if (Get("BRC_AZURE_CLI") == "1") return new Credentials(new AzureCliCredential(new AzureCliCredentialOptions { TenantId = Get("BRC_TENANT_ID") }));
        var tenant = Get("BRC_TENANT_ID");
        var client = Get("BRC_CLIENT_ID");
        if (tenant == null || client == null)
        {
            throw new AuthException("No credentials. Set BRC_TENANT_ID and BRC_CLIENT_ID with BRC_CLIENT_SECRET or BRC_CLIENT_CERTIFICATE for a service principal, set BRC_AZURE_CLI=1 to use the Azure CLI's sign-in, or pass --login to sign in.");
        }
        if (Get("BRC_CLIENT_SECRET") is string secret) return new Credentials(new ClientSecretCredential(tenant, client, secret));
        if (Get("BRC_CLIENT_CERTIFICATE") is string path)
        {
            if (Get("BRC_CLIENT_CERTIFICATE_PASSWORD") is string password)
            {
                try
                {
                    var certificate = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadPkcs12FromFile(path, password);
                    return new Credentials(new ClientCertificateCredential(tenant, client, certificate));
                }
                catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or IOException)
                {
                    throw new AuthException("BRC_CLIENT_CERTIFICATE couldn't be loaded (" + e.GetType().Name + "): check the path and BRC_CLIENT_CERTIFICATE_PASSWORD.", e);
                }
            }
            return new Credentials(new ClientCertificateCredential(tenant, client, path));
        }
        throw new AuthException("BRC_CLIENT_ID is set, but neither BRC_CLIENT_SECRET nor BRC_CLIENT_CERTIFICATE is.");
    }

    internal TokenCredential Credential => credential;

    public async Task<string> GetAsync(Uri environment, CancellationToken cancel)
    {
        try
        {
            var scope = environment.GetLeftPart(UriPartial.Authority) + "/.default";
            return (await credential.GetTokenAsync(new TokenRequestContext([scope]), cancel)).Token;
        }
        catch (AuthenticationFailedException e)
        {
            // The service's message names the tenant, client and reason (AADSTS codes), never the secret.
            throw new AuthException("Sign-in failed: " + FirstLine(e.Message), e);
        }
    }

    private static string FirstLine(string text) => text.Split('\n')[0].Trim();
}
