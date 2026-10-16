using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Events;
using System;
using System.IO;
using System.Net;

namespace IczpNet.AbpCommons;

public static class DailyFileLoggingExtensions
{
    public static LoggerConfiguration WithDailyLogFiles(this LoggerConfiguration logger, IConfiguration configuration)
    {
        var settings = configuration.GetSection("LogFiles");
        var rootPath = settings["RootPath"] ?? "Logs";
        var instanceName = Dns.GetHostName();
        var minimumLevel = settings.GetValue("MinimumLevel", LogEventLevel.Information);
        var fileSizeLimit = settings.GetValue<long>("FileSizeLimitBytes", 100 * 1024 * 1024);
        var retainedFileCount = settings.GetValue("RetainedFileCountLimit", 31);
        const string outputTemplate = "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level}] [{SourceContext}] [{Method}] {Message:lj}{NewLine}{Exception}";

        // Fail startup on an unwritable mount instead of silently losing file logs.
        Directory.CreateDirectory(rootPath);
        var probePath = Path.Combine(rootPath, $".write-probe-{Guid.NewGuid():N}");
        using (new FileStream(probePath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }

        Serilog.Debugging.SelfLog.Enable(message => Console.Error.WriteLine(message));

        return logger
            .MinimumLevel.Is(minimumLevel)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Instance", instanceName)
            .WriteTo.Console(outputTemplate: outputTemplate)
            .WriteTo.Async(sinks =>
            {
                sinks.File(Path.Combine(rootPath, "All", $"log-{instanceName}-.log"),
                    outputTemplate: outputTemplate, rollingInterval: RollingInterval.Day,
                    fileSizeLimitBytes: fileSizeLimit, rollOnFileSizeLimit: true,
                    retainedFileCountLimit: retainedFileCount);

                foreach (var level in Enum.GetValues<LogEventLevel>())
                {
                    sinks.Logger(levelLogger => levelLogger
                        .MinimumLevel.Is(minimumLevel)
                        .Filter.ByIncludingOnly(logEvent => logEvent.Level == level)
                        .WriteTo.File(Path.Combine(rootPath, level.ToString(), $"log-{instanceName}-.log"),
                            outputTemplate: outputTemplate, rollingInterval: RollingInterval.Day,
                            fileSizeLimitBytes: fileSizeLimit, rollOnFileSizeLimit: true,
                            retainedFileCountLimit: retainedFileCount));
                }
            }, blockWhenFull: true);
    }
}
