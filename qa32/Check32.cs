using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using ShiBiao;
public static class Check32 {
    [STAThread] public static void Main(){
        LocalMode.Apply();
        var app=new Application();
        var ui=new Desktop();
        foreach(string label in new string[]{"StartSnip","StartText","StartWord","AsExcel","AsText","AsWord","DocText","Snip","CopyText","SaveWord","SaveText"})
            if(ui.Win.FindName(label)==null)throw new Exception("Missing control "+label);
        Console.WriteLine("WPF CHECK loaded all input and export commands");
        string folder="samples32/";
        var grid=Picture.Open(folder+"grid.png");
        var note=Picture.Open(folder+"notice.png");
        WordExport.Write(folder+"photo.docx",grid,new System.Collections.Generic.List<WordPart>(),true);
        Action<string,int> progress=(s,n)=>{};
        using(var engine=new Engine()){
            var scan=engine.Read(grid,null,true,false,progress,CancellationToken.None);
            Console.WriteLine("WPF TABLE "+scan.Table.Rows+" x "+scan.Table.Cols);
            Export.Save(scan.Table,folder+"grid.xlsx",false,false,false,true);
        }
        foreach(string name in new string[]{"grid","notice"}){
            var page=DocReader.Read(name=="grid"?grid:note,null,false,progress,CancellationToken.None);
            File.WriteAllText(folder+name+".txt",page.Plain(),new System.Text.UTF8Encoding(true));
            WordExport.Write(folder+name+".docx",page.Page,page.Parts,false);
            Console.WriteLine("WPF DOCUMENT "+name+" chars="+page.Plain().Length+" parts="+page.Parts.Count);
        }
        ui.Win.Close();
    }
}