using Microsoft.AspNetCore.DataProtection;
using YMo_BE.Services.Customers;
namespace YMo_BE.Helpers;
public sealed class CustomerPlacesOptions
{
    public bool Enabled { get; set; }
    public string ApiKey { get; set; } = "";
    public int RequestsPerMinute { get; set; } = 60;
    public int RequestsPerDay { get; set; } = 200;
}
public static class CustomerPlaces
{
    public static IServiceCollection AddCustomerPlaces(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CustomerPlacesOptions>().BindConfiguration("CustomerPlaces").PostConfigure(options => {
            if (string.IsNullOrWhiteSpace(options.ApiKey)) options.ApiKey = configuration["Dispatch:GoogleRoutesApiKey"] ?? "";
        }).Validate(o => o.RequestsPerMinute is >= 1 and <= 300 && o.RequestsPerDay is >= 1 and <= 10000 &&
            (!o.Enabled || !string.IsNullOrWhiteSpace(o.ApiKey)), "CustomerPlaces configuration is invalid.").ValidateOnStart();
        services.AddSingleton<CustomerPlacesBudget>();
        services.AddHttpClient<CustomerPlacesService>(http => http.Timeout = TimeSpan.FromSeconds(6))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false }).RemoveAllLoggers();
        services.AddHttpClient<CustomerRouteService>(http => http.Timeout = TimeSpan.FromSeconds(8))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false }).RemoveAllLoggers();
        services.AddDataProtection();
        services.AddScoped<ICustomerFareRates, CustomerFareRates>();
        services.AddScoped<CustomerQuoteTokens>();
        services.AddScoped<CustomerQuoteService>();
        return services;
    }
}
