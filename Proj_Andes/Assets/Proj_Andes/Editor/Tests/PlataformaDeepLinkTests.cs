using System.Xml;
using NUnit.Framework;

// Plataforma opens each app with {scheme}://play?token=...; only that exact shape, for this app's scheme, is a launch.
public class PlataformaDeepLinkTests
{
    const string Juegos = "miniseljuegos";

    [TestCase("miniseljuegos://play?token=7f3k9Qm2xP", "7f3k9Qm2xP")]
    [TestCase("MiniselJuegos://PLAY?token=abc", "abc")]
    [TestCase("miniseljuegos://play/?token=abc", "abc")]
    [TestCase("miniseljuegos://play?x=1&token=abc&y=2", "abc")]
    [TestCase("miniseljuegos://play?token=a%2Bb%3D", "a+b=")]
    [TestCase("miniseljuegos://play?token=a+b", "a+b")]
    [TestCase("  miniseljuegos://play?token=abc  ", "abc")]
    public void AcceptsLaunchLinks(string url, string expected)
    {
        Assert.IsTrue(PlataformaDeepLink.TryGetToken(url, Juegos, out var token));
        Assert.AreEqual(expected, token);
    }

    [TestCase("miniselhistorias://play?token=abc")] //the other app's link
    [TestCase("miniseljuegos://open?token=abc")]
    [TestCase("miniseljuegos://play/extra?token=abc")]
    [TestCase("miniseljuegos://play?token=")]
    [TestCase("miniseljuegos://play?token=%20")]
    [TestCase("miniseljuegos://play?tok=abc")]
    [TestCase("miniseljuegos://play")]
    [TestCase("https://play?token=abc")]
    [TestCase("not a link")]
    [TestCase("")]
    [TestCase(null)]
    public void RejectsAnythingElse(string url)
    {
        Assert.IsFalse(PlataformaDeepLink.TryGetToken(url, Juegos, out var token));
        Assert.IsNull(token);
    }

    [Test]
    public void NoSchemeMeansNoLaunch() => Assert.IsFalse(PlataformaDeepLink.TryGetToken("miniseljuegos://play?token=abc", "", out _));

    [Test]
    public void ManifestGetsOneFilterOnTheLauncherActivity()
    {
        const string ns = "http://schemas.android.com/apk/res/android";
        var doc = new XmlDocument();
        doc.LoadXml($@"<manifest xmlns:android=""{ns}""><application>
            <activity android:name=""Other""/>
            <activity android:name=""com.unity3d.player.UnityPlayerActivity"">
              <intent-filter><action android:name=""android.intent.action.MAIN""/><category android:name=""android.intent.category.LAUNCHER""/></intent-filter>
            </activity></application></manifest>");

        var activity = AndroidDeepLinkPostprocessor.FindLauncherActivity(doc);
        Assert.AreEqual("com.unity3d.player.UnityPlayerActivity", activity.GetAttribute("name", ns));
        AndroidDeepLinkPostprocessor.AddIntentFilter(doc, activity, Juegos);
        AndroidDeepLinkPostprocessor.AddIntentFilter(doc, activity, Juegos); //a second run must not duplicate it

        var data = activity.GetElementsByTagName("data");
        Assert.AreEqual(1, data.Count);
        Assert.AreEqual(Juegos, ((XmlElement)data[0]).GetAttribute("scheme", ns));
        Assert.AreEqual("play", ((XmlElement)data[0]).GetAttribute("host", ns));
        Assert.AreEqual(2, activity.GetElementsByTagName("intent-filter").Count);
    }
}
