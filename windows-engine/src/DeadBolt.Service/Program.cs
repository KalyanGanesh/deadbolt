using DeadBolt.Service;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "DeadBoltService";
});

builder.Services.AddHostedService<DeadBoltWorker>();
builder.Logging.AddConsole();

var host = builder.Build();
host.Run();
