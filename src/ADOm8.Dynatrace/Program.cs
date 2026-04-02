using ADOm8.Dynatrace;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var host = new HostBuilder()
    .ConfigureFunctionsWorkerDefaults()
    .ConfigureServices(services =>
    {
        services.AddApplicationInsightsTelemetryWorkerService();
        services.ConfigureFunctionsApplicationInsights();

        services.AddHttpClient<DynatraceIngestFunction>(client =>
        {
            var ingestionUrl = Environment.GetEnvironmentVariable("ADOM8_INGESTION_URL")
                ?? throw new InvalidOperationException("ADOM8_INGESTION_URL environment variable is required.");
            client.BaseAddress = new Uri(ingestionUrl);
            client.DefaultRequestHeaders.Add("Accept", "application/json");
        });

        services.AddSingleton<DynatraceNormalizer>();
    })
    .Build();

host.Run();
