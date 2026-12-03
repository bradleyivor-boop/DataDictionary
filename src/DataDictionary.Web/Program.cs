using DataDictionary.Application.Abstractions;
using DataDictionary.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddHealthChecks();

var app = builder.Build();

app.MapHealthChecks("/health").AllowAnonymous();

app.Run();

// Exposed for integration tests (WebApplicationFactory).
public partial class Program;
