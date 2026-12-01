using CivicVoice.Shared.Hosting;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCivicVoiceApi(builder.Configuration);
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();
app.UseCivicVoiceApiInfrastructure();
app.MapControllers();
app.MapReverseProxy();
app.Run();
