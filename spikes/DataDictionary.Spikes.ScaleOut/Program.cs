// P0 scale-out spike (AC-P0-12): a local stand-in for the production load balancer.
// Round-robin for new clients, cookie session affinity so a Blazor Server circuit stays on one instance,
// active health checks so a stopped instance is skipped. WebSocket upgrade (SignalR) is proxied by default.
using Yarp.ReverseProxy.Configuration;

var builder = WebApplication.CreateBuilder(args);

var addresses = builder.Configuration.GetSection("Destinations").Get<string[]>()
    ?? ["http://localhost:5101", "http://localhost:5102"];

var routes = new[]
{
    new RouteConfig { RouteId = "all", ClusterId = "web", Match = new RouteMatch { Path = "{**catch-all}" } },
};

var clusters = new[]
{
    new ClusterConfig
    {
        ClusterId = "web",
        LoadBalancingPolicy = "RoundRobin",
        SessionAffinity = new SessionAffinityConfig
        {
            Enabled = true,
            Policy = "Cookie",
            FailurePolicy = "Redistribute",
            AffinityKeyName = ".DataDictionary.Affinity",
        },
        HealthCheck = new HealthCheckConfig
        {
            Active = new ActiveHealthCheckConfig
            {
                Enabled = true,
                Interval = TimeSpan.FromSeconds(1),
                Timeout = TimeSpan.FromSeconds(1),
                Policy = "ConsecutiveFailures",
                Path = "/health",
            },
        },
        Destinations = addresses
            .Select((address, index) => (Name: $"instance{index}", Config: new DestinationConfig { Address = address }))
            .ToDictionary(d => d.Name, d => d.Config),
    },
};

builder.Services.AddReverseProxy().LoadFromMemory(routes, clusters);

var app = builder.Build();
app.MapReverseProxy();
app.Run();
