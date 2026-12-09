using System.CommandLine;
using DERP.Inventory;
using Microsoft.EntityFrameworkCore;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command ItemMeasurements()
    {
        var group = new Command("measurements", "Packaged outer dimensions and gross weight for an explicit stocking quantity; no quantity conversions.");
        foreach (var verb in new[] { "list", "add", "update", "remove" })
        {
            var number = new Argument<string>("number") { Description = "Owning item number." };
            var profileId = new Argument<Guid>("profile-id");
            var version = new Option<Guid>("--version") { Required = true, Description = "Expected profile version from list/show; stale writes are rejected." };
            var quantity = Required("--quantity", "Represented quantity in the item's immutable stocking unit.");
            var height = Required("--height", "Outer package height, positive with up to four decimals.");
            var width = Required("--width", "Outer package width.");
            var length = Required("--length", "Outer package length.");
            var dimensionUnit = Required("--dimension-unit", "Millimeter, Centimeter, Meter, Inch or Foot.");
            var weight = Required("--weight", "Gross weight including packaging.");
            var weightUnit = Required("--weight-unit", "Gram, Kilogram, Ounce or Pound.");
            var command = new Command(verb, verb switch
            {
                "list" => "Inspect profiles, derived bounding volume, audit stamps and versions.",
                "add" => "Add one packaged profile for a represented quantity.",
                "update" => "Replace all measurements; item, presentation and quantity remain immutable.",
                _ => "Remove an obsolete profile; never moves stock."
            }) { number };
            if (verb is "update" or "remove") { command.Arguments.Add(profileId); command.Options.Add(version); }
            if (verb == "add") command.Options.Add(quantity);
            if (verb is "add" or "update")
                foreach (var option in new Option[] { height, width, length, dimensionUnit, weight, weightUnit }) command.Options.Add(option);
            Bind<InventoryDbContext>(command, verb != "list", async (db, parse, ct) =>
            {
                var item = await ItemAsync(db, parse.GetValue(number)!, ct);
                if (verb == "list") return new(item.MeasurementProfiles.OrderBy(p => p.Quantity).ThenBy(p => p.Id).ToArray());
                ItemMeasurementProfile? profile = null;
                if (verb is "update" or "remove")
                {
                    profile = item.MeasurementProfiles.SingleOrDefault(p => p.Id == parse.GetValue(profileId))
                        ?? throw new KeyNotFoundException("Measurement profile was not found on this item.");
                    if (parse.GetValue(version) == Guid.Empty || profile.Version != parse.GetValue(version))
                        throw new DbUpdateConcurrencyException("The profile changed. Reload before saving.");
                }
                if (verb == "remove")
                    return new(await ItemMasters(db).RemoveMeasurements(new(item.Id, profile!.Id, parse.GetValue(version)), ct));
                var h = Amount(parse.GetValue(height));
                var w = Amount(parse.GetValue(width));
                var l = Amount(parse.GetValue(length));
                var mass = Amount(parse.GetValue(weight));
                var dimensions = MeasurementUnit<LengthUnit>(parse.GetValue(dimensionUnit)!);
                var massUnit = MeasurementUnit<MassUnit>(parse.GetValue(weightUnit)!);
                return new(await ItemMasters(db).SaveMeasurements(new(item.Id,
                    verb == "add" ? null : profile!.Id, verb == "add" ? null : parse.GetValue(version),
                    verb == "add" ? Amount(parse.GetValue(quantity)) : profile!.Quantity,
                    h, w, l, dimensions, mass, massUnit), ct));
            }, (services, configure) => services.AddDerpInventory(configure));
            group.Subcommands.Add(command);
        }
        return group;
    }

    private static T MeasurementUnit<T>(string value) where T : struct, Enum =>
        Enum.GetNames<T>().Any(name => name.Equals(value, StringComparison.OrdinalIgnoreCase))
            && Enum.TryParse<T>(value, true, out var unit)
            ? unit : throw new ArgumentException($"Choose a named {typeof(T).Name}: {string.Join(", ", Enum.GetNames<T>())}.");
}
