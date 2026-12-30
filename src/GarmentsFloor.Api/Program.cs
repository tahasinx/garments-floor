using GarmentsFloor.Api;

// The demo factory, kept in memory. GarmentsFloor.Host runs the same app on SQL Server.
await FloorApp.Build(args).RunAsync();
