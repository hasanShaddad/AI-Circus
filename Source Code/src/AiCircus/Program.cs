using AiCircus;

var app = AppHost.Build(args);
await AppHost.MigrateAsync(app);
app.Run();
