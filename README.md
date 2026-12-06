# bracecast CLI

The source of [`bracecast`](https://www.nuget.org/packages/bracecast), the command-line tool for [Bracecast](https://bracecast.io), which turns Dynamics 365 and Dataverse records into PDFs, emails, text and record cards. It exports, imports, validates and diffs template packages, so templates live in Git and move between environments through your own pipelines.

```
dotnet tool install --global bracecast
bracecast validate ./templates
bracecast import ./templates --env https://contoso-test.crm.dynamics.com --dry-run
```

- Guide: [bracecast.io/docs/alm](https://bracecast.io/docs/alm), and every command and option: [bracecast.io/docs/alm/cli](https://bracecast.io/docs/alm/cli).
- Starter templates and example pipelines: [bracecast-io/templates](https://github.com/bracecast-io/templates).

## Building

The .NET 10 SDK, then:

```
cd cli
dotnet test
```

- `cli/`: the tool and its tests.
- `contracts/`: the JSON Schemas it validates packages against, and examples its tests read.
- `dataverse/plugins/Alm/PackageHash.cs`: the package content hash, shared with the Bracecast plug-ins in Dataverse.
- `gallery/`: the starters and label stocks the tests validate.

These folders keep the layout of Bracecast’s own repository, which this one is published from. Issues are welcome; changes are made there.

## Licence

MIT. See [LICENSE](LICENSE).
