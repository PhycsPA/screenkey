using ScreenKey.Windows.Service;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options => options.ServiceName = "ScreenKey Windows");
builder.Services.AddHostedService<LockMonitorWorker>();

var host = builder.Build();
host.Run();
