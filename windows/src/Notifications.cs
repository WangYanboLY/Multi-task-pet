using System;
using System.IO;
using System.Reflection;
using System.Xml.Linq;
using Microsoft.Win32;

namespace AgentPet;

/// <summary>
/// Windows notifications under the pet's own name and icon. Windows itself opens the conversation
/// on a click, also later from the notification center and when the pet is no longer running.
/// </summary>
static class Notifications
{
    public const string AppId = "AgentPet";

    /// <summary>Tells Windows who is talking. Repeated at every launch, because the program's folder may have moved.</summary>
    public static void Register()
    {
        try
        {
            using var entry = Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\" + AppId);
            entry.SetValue("DisplayName", "Agent Pet");
            entry.SetValue("IconUri", Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "icon.png"));
            // Without an activator Windows forgets a notification once its banner is gone. Links never call it.
            entry.SetValue("CustomActivator", "{6F0C8B1E-52B7-4E0D-9C53-0B7E6D1A9F42}");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
    }

    /// <summary>False if this Windows does not take it.</summary>
    public static bool Show(string title, string text, string? link)
    {
        try
        {
            var toast = new XElement("toast",
                new XElement("visual", new XElement("binding", new XAttribute("template", "ToastGeneric"), new XElement("text", title), new XElement("text", text))));
            if (link != null) toast.Add(new XAttribute("activationType", "protocol"), new XAttribute("launch", link));
            var content = Activator.CreateInstance(Find("Windows.Data.Xml.Dom", "XmlDocument"));
            Call(content, "LoadXml", toast.ToString(SaveOptions.DisableFormatting));
            var notifier = Find("Windows.UI.Notifications", "ToastNotificationManager").GetMethod("CreateToastNotifier", [typeof(string)])!.Invoke(null, [AppId]);
            Call(notifier, "Show", Activator.CreateInstance(Find("Windows.UI.Notifications", "ToastNotification"), content));
            return true;
        }
        catch (Exception error) when (error is TargetInvocationException or TypeLoadException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>A class of Windows itself, found by name so that building needs no extra package.</summary>
    public static Type Find(string area, string name) => Type.GetType($"{area}.{name}, {area}, ContentType=WindowsRuntime", true)!;

    static void Call(object target, string method, object argument) =>
        target.GetType().InvokeMember(method, BindingFlags.InvokeMethod | BindingFlags.Public | BindingFlags.Instance, null, target, [argument]);
}
