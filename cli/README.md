# bracecast

The Bracecast command-line tool. It exports, imports, validates and diffs Bracecast template packages, so templates live in Git and move between Dataverse environments through your own pipelines.

```
dotnet tool install --global bracecast
bracecast validate ./templates
bracecast export --env https://contoso-dev.crm.dynamics.com --out ./templates
bracecast import ./templates --env https://contoso-test.crm.dynamics.com --dry-run
bracecast import ./templates --env https://contoso-test.crm.dynamics.com --publish
bracecast diff ./templates --env https://contoso-test.crm.dynamics.com
```

Sign in with a service principal from environment variables (`BRC_TENANT_ID`, `BRC_CLIENT_ID`, and `BRC_CLIENT_SECRET` or `BRC_CLIENT_CERTIFICATE`), with `BRC_AZURE_CLI=1` to use the Azure CLI's sign-in (pipelines with workload identity federation, no secret), or with `--login` in a browser.

Exit codes:
- 0: success.
- 1: validation errors.
- 2: sign-in or connection failure.
- 3: a template was blocked or left as a draft.

Guide: https://bracecast.io/docs/alm
