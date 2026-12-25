using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

internal sealed partial class Launcher
{
    private const int RecentLimit=8;
    private readonly List<RecentSave> recentSaves=new List<RecentSave>();
    private readonly string recentFile;
    private Button recentButton;
    private ContextMenuStrip recentMenu;

    private sealed class RecentSave
    {
        internal string Path;
        internal bool MostWanted;
    }

    private static string DefaultRecentFile()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Pursuit Lab Launcher","recent-saves.tsv");
    }

    private void LoadRecentSaves()
    {
        if(string.IsNullOrEmpty(recentFile))return;
        try
        {
            if(!File.Exists(recentFile)||new FileInfo(recentFile).Length>32768)return;
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string line in File.ReadLines(recentFile).Take(RecentLimit))
            {
                string[] columns=line.Split(new[]{'\t'},2);
                if(columns.Length!=2||(columns[0]!="MW"&&columns[0]!="U2")||
                    !Path.IsPathRooted(columns[1]))continue;
                string path=Path.GetFullPath(columns[1]);
                if(seen.Add(path))recentSaves.Add(new RecentSave{Path=path,MostWanted=columns[0]=="MW"});
            }
        }
        catch(IOException){}
        catch(UnauthorizedAccessException){}
        catch(ArgumentException){}
    }

    private void RememberRecent(string path,bool isMostWanted)
    {
        string full=Path.GetFullPath(path);
        if(recentSaves.Count>0&&recentSaves[0].MostWanted==isMostWanted&&string.Equals(recentSaves[0].Path,full,StringComparison.OrdinalIgnoreCase))return;
        recentSaves.RemoveAll(item=>string.Equals(item.Path,full,StringComparison.OrdinalIgnoreCase));
        recentSaves.Insert(0,new RecentSave{Path=full,MostWanted=isMostWanted});
        if(recentSaves.Count>RecentLimit)recentSaves.RemoveAt(RecentLimit);
        SaveRecentSaves();
    }

    private void SaveRecentSaves()
    {
        if(recentButton!=null)recentButton.Enabled=recentSaves.Count>0;
        if(string.IsNullOrEmpty(recentFile))return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(recentFile));
            string lines=string.Join("\r\n",recentSaves.Select(item=>(item.MostWanted?"MW":"U2")+"\t"+item.Path));
            WriteExport(recentFile,Encoding.UTF8.GetBytes(lines));
        }
        catch(IOException){}
        catch(UnauthorizedAccessException){}
    }

    private sealed class RecentMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Ink.Raised; } }
        public override Color MenuBorder { get { return Ink.Line; } }
        public override Color MenuItemBorder { get { return Ink.Accent; } }
        public override Color MenuItemSelected { get { return Ink.AccentDim; } }
        public override Color SeparatorDark { get { return Ink.Line; } }
        public override Color SeparatorLight { get { return Ink.Line; } }
    }

    private void ShowRecentSaves()
    {
        if(recentMenu!=null)recentMenu.Dispose();
        var menu=recentMenu=new ContextMenuStrip{BackColor=Ink.Raised,ForeColor=TextColor,ShowImageMargin=false,
            Font=regular,ShowItemToolTips=true,Renderer=new ToolStripProfessionalRenderer(new RecentMenuColors())};
        foreach(var recent in recentSaves)
        {
            string caption=(recent.MostWanted?"Most Wanted":"Underground 2")+"  ·  "+Path.GetFileName(recent.Path);
            var item=new ToolStripMenuItem(caption){ToolTipText=recent.Path,ForeColor=TextColor};
            item.Click+=(s,e)=>Run(()=>{
                if(File.Exists(recent.Path)){OpenFromLibrary(recent.Path);return;}
                throw new FileNotFoundException("Kayıt eski konumunda bulunamadı. Taşındıysa Kayıt dosyası aç ile yeni konumunu seç.",recent.Path);
            });
            menu.Items.Add(item);
        }
        menu.Items.Add(new ToolStripSeparator());
        var clear=new ToolStripMenuItem("Geçmişi temizle"){ForeColor=TextColor};
        clear.Click+=(s,e)=>{recentSaves.Clear();SaveRecentSaves();};
        menu.Items.Add(clear);
        menu.Show(recentButton,new Point(0,recentButton.Height));
    }
}
