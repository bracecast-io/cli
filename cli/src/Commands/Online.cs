using System.CommandLine;
using Bracecast.Cli.Dataverse;

namespace Bracecast.Cli.Commands;

/// <summary>What export, import and diff share: the --env and --login options and how a client is made (tests replace it).</summary>
public static class Online
{
    public static readonly Option<string> Env = new("--env") { Description = "The environment's URL, such as https://contoso-dev.crm.dynamics.com.", Required = true };
    public static readonly Option<bool> Login = new("--login") { Description = "Sign in in the browser instead of using a service principal from BRC_TENANT_ID, BRC_CLIENT_ID and BRC_CLIENT_SECRET or BRC_CLIENT_CERTIFICATE." };

    /// <summary>Makes the client for an environment; tests replace it with one over a fake handler.</summary>
    public static Func<Uri, bool, DataverseClient> Connect = (env, login) =>
        new DataverseClient(new HttpClient { Timeout = TimeSpan.FromMinutes(3) }, env, Credentials.FromEnvironment(login));

    public static Uri? ParseEnv(string value, TextWriter error)
    {
        // Only the host counts: a URL copied from the app's address bar (/main.aspx?appid=…) would otherwise prefix every call.
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps) return new Uri(uri.GetLeftPart(UriPartial.Authority) + "/");
        error.WriteLine($"--env must be the environment's https URL, such as https://contoso-dev.crm.dynamics.com; got '{value}'.");
        return null;
    }

    /// <summary>Runs an online command, turning auth and connection failures into exit code 2 with a plain message.</summary>
    public static int Guard(TextWriter error, Func<int> run)
    {
        try
        {
            return run();
        }
        catch (AuthException e)
        {
            error.WriteLine(e.Message);
            return Exit.Connection;
        }
        catch (HttpRequestException e)
        {
            error.WriteLine($"Couldn't reach the environment: {e.Message}");
            return Exit.Connection;
        }
        catch (TaskCanceledException)
        {
            error.WriteLine("The environment didn't answer in time.");
            return Exit.Connection;
        }
        catch (Exception e) when (e is DataverseException or Newtonsoft.Json.JsonException)
        {
            // A call that can't go on at all (listing templates, an answer that isn't Dataverse's): the environment's fault, not the package's.
            error.WriteLine($"The environment refused the call: {e.Message}");
            return Exit.Connection;
        }
    }
}
