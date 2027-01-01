using MailEdi.Service;
using MailEdi.Service.Resources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.EventLog;

if (args is not ["--config", var folder])
{
    await Console.Error.WriteLineAsync(Messages.Get("Usage"));
    return 2;
}

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { ContentRootPath = AppContext.BaseDirectory });
builder.Services.AddWindowsService(options => options.ServiceName = "MailEDI");
if (OperatingSystem.IsWindows())
{
    builder.Services.Configure<EventLogSettings>(settings =>
    {
        if (OperatingSystem.IsWindows())
        {
            settings.SourceName = "MailEDI";
        }
    });
}

// Stopping waits for the mail in work.
builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromMinutes(3));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHostedService(services => new MailboxWorker(
    new MailboxPass(
        Path.GetFullPath(folder),
        GraphSession.Open,
        services.GetRequiredService<ILogger<MailboxPass>>(),
        services.GetRequiredService<TimeProvider>()),
    services.GetRequiredService<TimeProvider>()));

await builder.Build().RunAsync();
return 0;
