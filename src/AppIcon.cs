using System.Drawing;
using System.Reflection;

static class AppIcon {
    internal static Icon Load(){
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("AgendaBar.Icon"))
        using(var icon=new Icon(stream))return (Icon)icon.Clone();
    }
}
