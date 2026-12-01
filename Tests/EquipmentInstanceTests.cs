using System;
using System.IO;
using System.Linq;
using Strange_Universe.Game.Components.EquipmentComponents;
using Strange_Universe.Game.Components.ShipComponents;
using Strange_Universe.Game.Entities;
using Strange_Universe.Game.Entities.ShipParts;
using Strange_Universe.Tests.Fakes;
using Xunit;

namespace Strange_Universe.Tests;

/// <summary>Every ship holds its own copy of its equipment, so weapon cooldowns are never shared.</summary>
public class EquipmentInstanceTests
{
    private static string TempPath() => Path.Combine(Path.GetTempPath(), $"su-equip-{Guid.NewGuid():N}.json");

    private static string AnyPrimaryWeaponName() => EquipmentCatalog.All.OfType<WeaponComponent>().First(w => w.IsPrimary).EquipmentName;

    [Fact]
    public void LoadingASave_GivesTheShipItsOwnCopies_RestoredFromTheirNames()
    {
        string path = TempPath();
        try
        {
            var saves = new FileSaveService(path);
            var universe = new Universe("One", "one-seed");
            universe.Player.Equipment.Clear();
            universe.Player.Equipment.Add(EquipmentComponent.Create(AnyPrimaryWeaponName()));
            universe.Player.Equipment.Add(EquipmentComponent.Create(AnyPrimaryWeaponName()));
            saves.Save(universe);

            var loaded = new FileSaveService(path).LoadAll().Single().Player;

            var guns = loaded.Equipment.OfType<WeaponComponent>().ToList();
            Assert.Equal(2, guns.Count);
            var catalogCopy = (WeaponComponent)EquipmentComponent.Create(guns[0].EquipmentName);
            Assert.Equal(catalogCopy.Damage, guns[0].Damage); // the full stats are restored from the name
            Assert.NotSame(guns[0], guns[1]);

            guns[0].TryFire(loaded);
            Assert.True(guns[1].CanFire);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
