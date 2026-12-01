using CivicVoice.Shared.Hosting;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCivicVoiceApi();

var app = builder.Build();
app.UseCivicVoiceApiInfrastructure();
app.MapControllers();
app.Run();
