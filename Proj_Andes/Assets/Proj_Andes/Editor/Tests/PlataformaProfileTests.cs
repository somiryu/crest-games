using NUnit.Framework;
using Newtonsoft.Json;

// Plataforma is the source of truth for the profiles it launches: its data becomes a normalized profile, missing codes
// come from the text, missing data is unknown (99), and an existing profile is overwritten but keeps its id and game state.
public class PlataformaProfileTests
{
    static PlataformaClient.Participant Full() => new PlataformaClient.Participant
    {
        pin = "48213907", genero = "masculino", gen_cod = 0, edad = 12, grado = 9,
        nivel = "superior", nivel_cod = 4, sector = "privado rural", sector_cod = 3, lugar_nacimiento = "Bogota",
    };

    [Test]
    public void FullParticipant()
    {
        var p = PlataformaSession.FromParticipant("0272", Full());
        Assert.AreEqual("48213907", p.pin);
        Assert.AreEqual("0272", p.id_proyecto);
        Assert.AreEqual(12, p.edad);
        Assert.AreEqual(9, p.grado);
        Assert.AreEqual(("masculino", 0), (p.genero, p.gen_cod));
        Assert.AreEqual(("superior", 4), (p.nivel, p.nivel_cod));
        Assert.AreEqual(("privado rural", 3), (p.sector, p.sector_cod));
        Assert.AreEqual("Bogota", p.lugar_nacimiento);
        Assert.AreEqual(AppVersion.Number, p.version_app);
    }

    [Test]
    public void TextOnlyGetsItsCodes()
    {
        //As staging answered for historias
        var p = PlataformaSession.FromParticipant("0272", new PlataformaClient.Participant
        {
            pin = "48213907", genero = "femenino", edad = 12, grado = 9, nivel = "secundaria", sector = "publico urbano",
        });
        Assert.AreEqual(("femenino", 1), (p.genero, p.gen_cod));
        Assert.AreEqual(("secundaria", 3), (p.nivel, p.nivel_cod));
        Assert.AreEqual(("publico urbano", 1), (p.sector, p.sector_cod));
        Assert.AreEqual("99", p.lugar_nacimiento);
    }

    [Test]
    public void CodeOnlyGetsItsText()
    {
        var p = PlataformaSession.FromParticipant("0272", new PlataformaClient.Participant { pin = "1", gen_cod = 1, nivel_cod = 2, sector_cod = 2 });
        Assert.AreEqual(("femenino", 1), (p.genero, p.gen_cod));
        Assert.AreEqual(("primaria", 2), (p.nivel, p.nivel_cod));
        Assert.AreEqual(("publico rural", 2), (p.sector, p.sector_cod));
    }

    [Test]
    public void NothingIsUnknown()
    {
        var p = PlataformaSession.FromParticipant("0272", new PlataformaClient.Participant { pin = "1" });
        Assert.AreEqual(99, p.edad);
        Assert.AreEqual(99, p.grado);
        Assert.AreEqual(((string)null, 99), (p.genero, p.gen_cod));
        Assert.AreEqual(((string)null, 99), (p.nivel, p.nivel_cod));
        Assert.AreEqual(((string)null, 99), (p.sector, p.sector_cod));
        Assert.AreEqual("99", p.lugar_nacimiento);
    }

    [Test]
    public void BirthplaceIsCleanedLikeTheForm() =>
        Assert.AreEqual("Bogota- Colombia", PlataformaSession.FromParticipant("0272", new PlataformaClient.Participant { pin = "1", lugar_nacimiento = " Bogota, Colombia " }).lugar_nacimiento);

    [Test]
    public void OverwritesAnExistingProfileButKeepsItsIdAndGameState()
    {
        var existing = new UserData { pin = "48213907", id_proyecto = "0272", edad = 11, grado = 8, gender = UserGender.Masculino, level = UserLevel.Primaria, schoolSector = UserSector.PublicoRural, lugar_nacimiento = "Cali", Coins = 40 };
        existing.myCollectionMonsters.Add("m1");
        var id = existing.id_jugador;

        PlataformaSession.ApplyTo(existing, PlataformaSession.FromParticipant("0272", new PlataformaClient.Participant
        {
            pin = "48213907", genero = "femenino", edad = 12, grado = 9, nivel = "secundaria", sector = "publico urbano",
        }));

        Assert.AreEqual(id, existing.id_jugador);
        Assert.AreEqual(40, existing.Coins);
        Assert.AreEqual(1, existing.myCollectionMonsters.Count);
        Assert.AreEqual((12, 9), (existing.edad, existing.grado));
        Assert.AreEqual(("femenino", 1), (existing.genero, existing.gen_cod));
        Assert.AreEqual(("secundaria", 3), (existing.nivel, existing.nivel_cod));
        Assert.AreEqual(("publico urbano", 1), (existing.sector, existing.sector_cod));
        Assert.AreEqual("99", existing.lugar_nacimiento); //Plataforma didn't send it: its "unknown" wins
    }

    [Test]
    public void MissingGenderDoesNotFallBackToALegacyOne()
    {
        //A 2024 profile that only has the old sexo_field
        var existing = JsonConvert.DeserializeObject<UserData>("{\"id_jugador\":\"x\",\"pin\":\"1\",\"id_proyecto\":\"0272\",\"sexo_field\":\"Mujer\",\"sexo_cod\":1}");
        Assert.AreEqual(UserGender.Femenino, existing.gender);

        PlataformaSession.ApplyTo(existing, PlataformaSession.FromParticipant("0272", new PlataformaClient.Participant { pin = "1" }));
        Assert.AreEqual(UserGender.NONE, existing.gender);
        Assert.AreEqual(99, existing.gen_cod);
    }
}
