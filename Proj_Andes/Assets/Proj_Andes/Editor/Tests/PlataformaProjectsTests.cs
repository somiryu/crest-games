using NUnit.Framework;
using UnityEngine;

// Projects marked "Proyecto de Plataforma" in the CMS can't be registered or chosen by hand; the list survives offline.
public class PlataformaProjectsTests
{
    const string Key = "PlataformaProjectCodes";
    string saved;

    [SetUp]
    public void SetUp()
    {
        saved = PlayerPrefs.HasKey(Key) ? PlayerPrefs.GetString(Key) : null;
        PlayerPrefs.DeleteKey(Key);
        PlataformaProjects.ReloadForTests();
    }

    [TearDown]
    public void TearDown()
    {
        if (saved != null) PlayerPrefs.SetString(Key, saved); else PlayerPrefs.DeleteKey(Key);
        PlataformaProjects.ReloadForTests();
    }

    [Test]
    public void NeverReadAllowsEverything() => Assert.IsFalse(PlataformaProjects.IsPlataforma("0272"));

    [Test]
    public void MarkedProjectsAreBlockedAndOthersNot()
    {
        PlataformaProjects.Set(new[] { "0272", " 0300 " });
        Assert.IsTrue(PlataformaProjects.IsPlataforma("0272"));
        Assert.IsTrue(PlataformaProjects.IsPlataforma(" 0272 "), "spaces typed around the code don't get around it");
        Assert.IsTrue(PlataformaProjects.IsPlataforma("0300"));
        Assert.IsFalse(PlataformaProjects.IsPlataforma("272"), "codes are compared exactly");
        Assert.IsFalse(PlataformaProjects.IsPlataforma("0001"));
        Assert.IsFalse(PlataformaProjects.IsPlataforma(""));
        Assert.IsFalse(PlataformaProjects.IsPlataforma(null));
    }

    [Test]
    public void TheListSurvivesARestartAndCanBeEmptiedAgain()
    {
        PlataformaProjects.Set(new[] { "0272" });
        PlataformaProjects.ReloadForTests();
        Assert.IsTrue(PlataformaProjects.IsPlataforma("0272"));
        PlataformaProjects.Set(new string[0]); //the mark was removed in the CMS
        PlataformaProjects.ReloadForTests();
        Assert.IsFalse(PlataformaProjects.IsPlataforma("0272"));
    }
}
