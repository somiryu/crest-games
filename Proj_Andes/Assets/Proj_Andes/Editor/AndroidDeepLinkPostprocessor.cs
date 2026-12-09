using System.IO;
using System.Linq;
using System.Xml;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEngine;

/// <summary>
/// Registers the active app flavor's deep link scheme ({scheme}://play) on the launcher activity of the generated
/// Gradle project. Done at build time because both apps come from this project and need different schemes,
/// so a fixed AndroidManifest.xml can't serve both (and Assets/Plugins/Android is not in git).
/// </summary>
public class AndroidDeepLinkPostprocessor : IPostGenerateGradleAndroidProject
{
    const string AndroidNs = "http://schemas.android.com/apk/res/android";
    public int callbackOrder => 100;

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        AppFlavor.ClearCache();
        var scheme = AppFlavor.Current.deepLinkScheme;
        if (string.IsNullOrWhiteSpace(scheme))
        {
            Debug.LogWarning($"Deep links: {AppFlavor.Current.name} has no deepLinkScheme, the APK won't open Plataforma links");
            return;
        }
        var manifestPath = Path.Combine(path, "src", "main", "AndroidManifest.xml");
        if (!File.Exists(manifestPath)) throw new BuildFailedException("Deep links: manifest not found at " + manifestPath);

        var doc = new XmlDocument();
        doc.Load(manifestPath);
        var activity = FindLauncherActivity(doc);
        if (activity == null) throw new BuildFailedException("Deep links: no launcher activity in " + manifestPath);
        AddIntentFilter(doc, activity, scheme.Trim().ToLowerInvariant());
        doc.Save(manifestPath);
        Debug.Log($"Deep links: registered {scheme}://{PlataformaDeepLink.PlayAction} in {manifestPath}");
    }

    public static XmlElement FindLauncherActivity(XmlDocument doc)
    {
        return doc.GetElementsByTagName("activity").OfType<XmlElement>().FirstOrDefault(activity =>
            activity.GetElementsByTagName("action").OfType<XmlElement>()
                .Any(a => a.GetAttribute("name", AndroidNs) == "android.intent.action.MAIN"));
    }

    /// <summary>Adds the VIEW intent filter for scheme://play, once (running it twice doesn't duplicate it).</summary>
    public static void AddIntentFilter(XmlDocument doc, XmlElement activity, string scheme)
    {
        var alreadyThere = activity.GetElementsByTagName("data").OfType<XmlElement>()
            .Any(d => d.GetAttribute("scheme", AndroidNs) == scheme);
        if (alreadyThere) return;

        var filter = doc.CreateElement("intent-filter");
        filter.AppendChild(Named(doc, "action", "android.intent.action.VIEW"));
        filter.AppendChild(Named(doc, "category", "android.intent.category.DEFAULT"));
        filter.AppendChild(Named(doc, "category", "android.intent.category.BROWSABLE"));
        var data = doc.CreateElement("data");
        data.SetAttribute("scheme", AndroidNs, scheme);
        data.SetAttribute("host", AndroidNs, PlataformaDeepLink.PlayAction);
        filter.AppendChild(data);
        activity.AppendChild(filter);
    }

    static XmlElement Named(XmlDocument doc, string tag, string name)
    {
        var element = doc.CreateElement(tag);
        element.SetAttribute("name", AndroidNs, name);
        return element;
    }
}
