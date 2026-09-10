using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Pos.Commercial.Infrastructure.Persistence;

public sealed class PostgresXmlRepository(IDbContextFactory<CommercialDbContext> contextFactory) : IXmlRepository
{
    public IReadOnlyCollection<XElement> GetAllElements()
    {
        using var db = contextFactory.CreateDbContext();
        return db.DataProtectionKeys.AsNoTracking()
            .Select(x => x.Xml)
            .AsEnumerable()
            .Select(XElement.Parse)
            .ToArray();
    }

    public void StoreElement(XElement element, string friendlyName)
    {
        using var db = contextFactory.CreateDbContext();
        var row = db.DataProtectionKeys.SingleOrDefault(x => x.FriendlyName == friendlyName);
        if (row is null)
            db.DataProtectionKeys.Add(new() { FriendlyName = friendlyName, Xml = element.ToString(SaveOptions.DisableFormatting) });
        else
            row.Xml = element.ToString(SaveOptions.DisableFormatting);
        db.SaveChanges();
    }
}
