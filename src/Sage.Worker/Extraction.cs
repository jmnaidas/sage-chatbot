using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using UglyToad.PdfPig;

internal record Part(string Locator,string Body);
internal static class Extraction
{
    public static async Task<int> Child(string kind)
    {
        try{
            using var source=new MemoryStream();
            await Console.OpenStandardInput().CopyToAsync(source);
            if(source.Length>20*1024*1024)return 4;
            source.Position=0;
            var chunks=new List<Part>();
            void Add(string location,string text){
                text=text.ReplaceLineEndings("\n").Trim();
                if(text.Contains('\0'))throw new InvalidDataException();
                for(int i=0;i<text.Length;){
                    int end=Math.Min(text.Length,i+1800);
                    if(end<text.Length){
                        var split=text.LastIndexOfAny(['\n',' '],end-1,500);
                        if(split>i+1200)end=split;
                        if(char.IsHighSurrogate(text[end-1]))end--;
                    }
                    if(chunks.Count>=500)throw new InvalidDataException();
                    chunks.Add(new($"{location} · {i}–{end}",text[i..end]));
                    if(end==text.Length)break;
                    i=end-240;
                    if(char.IsLowSurrogate(text[i]))i++;
                }
            }
            if(kind==".pdf"){
                using var pdf=PdfDocument.Open(source);
                if(pdf.IsEncrypted)return 5;
                if(pdf.NumberOfPages>300)return 6;
                foreach(var page in pdf.GetPages())
                    Add($"Page {page.Number}",UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor.ContentOrderTextExtractor.GetText(page));
            }else if(kind==".docx"){
                using var zip=new ZipArchive(source,ZipArchiveMode.Read);
                if(zip.Entries.Count>1500||zip.Entries.Sum(x=>x.Length)>64*1024*1024||
                   zip.Entries.Any(x=>x.FullName.Contains("..")||x.FullName.StartsWith('/')||x.FullName.Contains('\\')||
                   x.FullName.EndsWith(".bin",StringComparison.OrdinalIgnoreCase)||x.Length>Math.Max(1048576,x.CompressedLength*200)))return 7;
                if(zip.GetEntry("[Content_Types].xml")==null||zip.Entries.Count(x=>x.FullName=="word/document.xml")!=1)return 4;
                foreach(var entry in zip.Entries.Where(x=>x.FullName.EndsWith(".rels",StringComparison.OrdinalIgnoreCase))){
                    using var relationships=XmlReader.Create(entry.Open(),new XmlReaderSettings{
                        DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1000000});
                    while(relationships.Read()){
                        if(relationships.NodeType==XmlNodeType.Element &&
                           string.Equals(relationships.GetAttribute("TargetMode"),"External",StringComparison.OrdinalIgnoreCase))return 7;
                    }
                }
                using var xml=XmlReader.Create(zip.GetEntry("word/document.xml")!.Open(),new XmlReaderSettings{
                    DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=8000000});
                var doc=XDocument.Load(xml);
                XNamespace w="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
                var body=doc.Root?.Element(w+"body")??throw new InvalidDataException();
                var buffer=new StringBuilder();
                foreach(var block in body.Elements()){
                    if(block.Name==w+"tbl"){
                        foreach(var row in block.Elements(w+"tr"))buffer.AppendLine(string.Join(" | ",row.Elements(w+"tc").Select(tc=>string.Concat(tc.Descendants(w+"t").Select(x=>x.Value)))));
                    }else if(block.Name==w+"p")buffer.AppendLine(string.Concat(block.Descendants(w+"t").Select(x=>x.Value)));
                }
                Add("Word body",buffer.ToString());
            }else Add("Text",new UTF8Encoding(false,true).GetString(source.ToArray()).TrimStart('\uFEFF'));
            if(chunks.Count==0)return 8;
            await JsonSerializer.SerializeAsync(Console.OpenStandardOutput(),chunks);
            return 0;
        }catch(Exception e){return e.GetType().Name.Contains("Encrypted")?5:4;}
    }
    public static async Task<Part[]> Read(byte[] bytes,string kind,CancellationToken ct)
    {
        var psi=new ProcessStartInfo(Environment.ProcessPath!){RedirectStandardOutput=true,RedirectStandardInput=true,RedirectStandardError=true,CreateNoWindow=true,UseShellExecute=false};
        if(Path.GetFileNameWithoutExtension(psi.FileName).Equals("dotnet",StringComparison.OrdinalIgnoreCase))psi.ArgumentList.Add(typeof(Extraction).Assembly.Location);
        psi.ArgumentList.Add("--parse");psi.ArgumentList.Add(kind);
        psi.Environment.Remove("SAGE_LAUNCHER_PIPE");
        psi.Environment.Remove("Sage__OwnerPassword");
        psi.Environment["DOTNET_GCHeapHardLimit"]="10000000";
        using var child=Process.Start(psi)!;
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);limit.CancelAfter(20000);
        try{
            var output=child.StandardOutput.ReadToEndAsync(limit.Token);
            await child.StandardInput.BaseStream.WriteAsync(bytes,limit.Token);
            child.StandardInput.Close();
            await child.WaitForExitAsync(limit.Token);
            if(child.ExitCode!=0)throw new InvalidDataException(child.ExitCode switch{
                5=>"encrypted",6=>"pdf_page_limit",7=>"unsafe_archive",8=>"no_text_ocr_unavailable",_=>"malformed_or_too_complex"});
            return JsonSerializer.Deserialize<Part[]>(await output)??throw new InvalidDataException();
        }finally{if(!child.HasExited)child.Kill(true);}
    }
}
