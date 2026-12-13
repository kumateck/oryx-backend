using APP.Mapper;
using AutoMapper;
using INFRASTRUCTURE.Context;
using Microsoft.Extensions.DependencyInjection;

namespace APP.Tests.Rnd;

internal static class RndTestMapper
{
    internal static IMapper Create(ApplicationDbContext db = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        if (db is not null) services.AddSingleton(db);
        services.AddAutoMapper(_ => { }, typeof(OryxMapper));
        return services.BuildServiceProvider().GetRequiredService<IMapper>();
    }
}
