using LightBilling.NetworkSync;
using System;
using System.Text.Json.Serialization;
using Db;
using LightBilling.Interfaces;
using LightBilling.Mapping;
using LightBilling.Repositories;
using LightBilling.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace LightBilling;

public class Program
{
    public static void Main(string[] args)
    {
        if (Array.Exists(args, arg => arg == "--migrate-only"))
        {
            using var db = new ApplicationDbContext();
            db.Database.Migrate();
            return;
        }

        var builder = WebApplication.CreateBuilder(args);
        // Only the standalone CLI implements router writes. Fail closed on a deployment mismatch.
        if (builder.Configuration.GetValue<bool>("router:Enabled"))
            throw new InvalidOperationException("MikroTik writes are unsupported in the preview API.");
        builder.Services.AddSerilog((services, logger) =>
            logger.ReadFrom.Configuration(builder.Configuration));
        var connection = builder.Configuration.GetConnectionString("db");
        if (string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException("Set ConnectionStrings__db");
        builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseNpgsql(connection));
        builder.Services.AddScoped<ISystemUserService, SystemUserService>();
        builder.Services.AddScoped<IHouseService, HouseService>();
        builder.Services.AddScoped<HouseMapper>();
        builder.Services.AddScoped<ITariffService, TariffService>();
        builder.Services.AddScoped<TariffMapper>();
        builder.Services.AddScoped<INetworkService, NetworkService>();
        builder.Services.AddScoped<SubnetMapper>();
        builder.Services.AddScoped<GreyAddressMapper>();
        builder.Services.AddScoped<WhiteAddressMapper>();
        builder.Services.AddScoped<IClientService, ClientService>();
        builder.Services.AddScoped<ClientMapper>();
        builder.Services.AddScoped<ClientRepository>();
        builder.Services.AddScoped<PaymentRepository>();
        builder.Services.AddScoped<IPaymentService, PaymentService>();
        builder.Services.AddScoped<IReportService, ReportService>();
        builder.Services.AddScoped<SystemUserMapper>();
        builder.Services.AddControllers().AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter<Api.Requests.Extensions.SortType>());
        });

        builder.Services.AddSingleton<NetworkPreview>();
        builder.Services.AddHostedService<NetworkPreview>(sp => sp.GetRequiredService<NetworkPreview>());
        builder.Services.AddHostedService<ResumeWorker>();
        var app = builder.Build();
        app.UseMiddleware<ErrorHandlingMiddleware>();
        app.MapGet("/api/Network/Preview", (NetworkPreview preview) => preview.Status);
        app.MapControllers();
        app.Run();
    }
}
