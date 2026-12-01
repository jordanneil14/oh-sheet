using OhSheet.Relay;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<RelayOptions>(builder.Configuration.GetSection("Relay"));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<Rooms>();
builder.Services.AddSignalR(o => o.MaximumReceiveMessageSize = 64 * 1024);

var app = builder.Build();

app.MapGet("/", () => "Oh Sheet! relay");
app.MapHub<RelayHub>("/relay");

app.Run();

/// <summary>Visible to the tests, which start the relay in memory.</summary>
public partial class Program;
