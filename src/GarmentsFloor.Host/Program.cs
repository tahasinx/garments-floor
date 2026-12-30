using GarmentsFloor.Api;
using GarmentsFloor.SqlServer;
using Microsoft.AspNetCore.DataProtection;

// Garments Floor on SQL Server. Set ConnectionStrings__Floor, and Demo__On=true for the invented factory.
var app = FloorApp.Build(args,
    (config, demoRows, firstRows) => new SqlFloorDatabase(config.GetConnectionString("Floor") ?? throw new InvalidOperationException("Set ConnectionStrings__Floor to a SQL Server connection string."), demoRows, firstRows),
    builder =>
    {
        // Without a lasting key, every restart would sign everybody out.
        if (builder.Configuration["Keys:Folder"] is { Length: > 0 } folder) builder.Services.AddDataProtection().PersistKeysToFileSystem(new(folder));
    },
    new() { Args = args, ContentRootPath = AppContext.BaseDirectory, WebRootPath = Path.Combine(AppContext.BaseDirectory, "web") });
await app.RunAsync();
