using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Reflection;
using NXOpen;
using CAM = NXOpen.CAM;

// Tibet NX 0.22 | NX 2512.8500 / .NET 8 | batch-edit pilot journal.
// Read-only by default; explicit restricted batch test edit only, with NX Undo and readback.
// Outputs a local HTML snapshot and optional modal Windows Forms dashboard; no network access.
public class TibetNX_JournalHub
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly string[] Keys = {"Operation", "Type", "Status", "PathExists", "Program", "Method", "Geometry", "Tool", "ToolType", "ToolNo", "Diameter", "FluteLength", "ToolHeight", "CornerRadius", "Flutes", "NoseRadius", "HolderLength", "RPM", "SpindleModeRaw", "MaxRPM", "CutFeed", "FeedUnit", "FeedInherited", "FeedExpression", "SurfaceSpeedRaw", "FeedPerToothRaw", "PartStock", "WallStock", "FloorStock", "FloorSameAsPart", "TurnRadialStock", "TurnFaceStock", "Tolerance0", "Tolerance1", "TimeRaw", "CutTimeRaw", "LengthRaw", "CutLengthRaw", "CutTimePct", "CutLengthPct", "Builder", "ToolBuilder", "Notes"};
    private static readonly string[] TR = {"Operasyon", "Tip", "Durum", "Takım yolu var", "Program", "Method", "Geometry", "Takım", "Takım tipi", "Takım no", "Çap", "Ağız boyu", "Takım yüksekliği", "Köşe R", "Ağız sayısı", "Uç R", "Tutucu boyu", "Devir (RPM)", "Spindle modu (ham)", "Maks. RPM", "Kesme ilerlemesi", "İlerleme modu", "İlerleme kalıtımı", "İlerleme ifadesi", "Vc (ham)", "Fz (ham)", "Part Stock", "Wall Stock", "Floor Stock", "Floor = Part", "Torna radyal pay", "Torna yüzey payı", "Tolerans Value0", "Tolerans Value1", "Süre (ham)", "Kesme süresi (ham)", "Yol (ham)", "Kesme yolu (ham)", "Kesme süre %", "Kesme yol %", "Operasyon builder", "Takım builder", "Okuma notları"};
    private class Row
    {
        public Dictionary<string,string> V = new Dictionary<string,string>();
        public List<string> Notes = new List<string>();
        public int ToolId;
        public Tag OpTag;
        public void Set(string k, object v) { if(v != null) V[k] = Format(v); }
        public string Get(string k) { string v; return V.TryGetValue(k,out v) ? v : ""; }
        public void Note(string s) { if(!Notes.Contains(s)) Notes.Add(s); }
    }
    private static string Format(object v)
    {
        if(v is double) { double d=(double)v; return double.IsNaN(d)||double.IsInfinity(d)?"":d.ToString("G15",Inv); }
        if(v is IFormattable) return ((IFormattable)v).ToString(null,Inv);
        return v.ToString();
    }
    private static string Error(Exception e) { while(e is TargetInvocationException && e.InnerException!=null) e=e.InnerException; return e.GetType().Name+": "+e.Message; }
    private static object Read(Row r,string label,Func<object> f)
    { try { return f(); } catch(Exception e) { r.Note(label+": "+Error(e)); return null; } }
    // Allowlisted public property paths only. Missing property = unsupported, not zero.
    private static object Prop(object o,string name)
    { if(o==null)return null; PropertyInfo p=o.GetType().GetProperty(name,BindingFlags.Instance|BindingFlags.Public); return p!=null && p.CanRead && p.GetIndexParameters().Length==0?p.GetValue(o,null):null; }
    private static object Path(Row r, object root, string label, params string[] path)
    { return Read(r,label,delegate { object o=root; foreach(string p in path) { o=Prop(o,p); if(o==null)break; } return o; }); }
    private static void Field(Row r,object root,string key,params string[] path) { r.Set(key,Path(r,root,key,path)); }
    private static void Direct(Row r,string key,Func<object> f) { r.Set(key,Read(r,key,f)); }
    private static void Destroy(Row r, Builder b, string label) { if(b!=null)try { b.Destroy(); }catch(Exception e){r.Note(label+" cleanup: "+Error(e));} }
    private static string GroupName(CAM.NCGroup g) { return g==null?null:g.Name; }
    private static double? Number(Row r,string key) { double d; return double.TryParse(r.Get(key),NumberStyles.Float,Inv,out d)&&!double.IsNaN(d)&&!double.IsInfinity(d)?(double?)d:null; }
    private static void Ratio(Row r,string total,string cut,string key) { double? a=Number(r,total),b=Number(r,cut); if(a.HasValue&&b.HasValue&&a.Value>0&&b.Value>=0&&b.Value<=a.Value+1e-8)r.Set(key,100*b.Value/a.Value); else if(a.HasValue&&b.HasValue&&(a.Value<0||b.Value<0||b.Value>a.Value+1e-8))r.Note(key+": inconsistent NX metric values"); }
    private static void ReadParameters(Row r,CAM.Operation op,CAM.CAMSetup setup)
    {
        CAM.OperationBuilder b=null;
        try
        {
            b=setup.CAMOperationCollection.CreateBuilder(op);
            if(b==null){r.Note("Operation builder returned null");return;}
            r.Set("Builder",b.GetType().Name);
            object feeds=Path(r,b,"FeedsBuilder","FeedsBuilder");
            if(feeds==null)r.Note("FeedsBuilder unavailable for this operation");
            Field(r,feeds,"RPM","SpindleRpmBuilder","Value");
            Field(r,feeds,"SpindleModeRaw","SpindleModeBuilder","Value");
            Field(r,feeds,"MaxRPM","SpindleMaximumRpmBuilder","Value");
            Field(r,feeds,"CutFeed","FeedCutBuilder","Value");
            Field(r,feeds,"FeedUnit","FeedCutBuilder","Unit");
            Field(r,feeds,"FeedInherited","FeedCutBuilder","InheritanceStatus");
            Field(r,feeds,"FeedExpression","FeedCutBuilder","ExpressionString");
            Field(r,feeds,"SurfaceSpeedRaw","SurfaceSpeedBuilder","Value");
            Field(r,feeds,"FeedPerToothRaw","FeedPerToothBuilder","Value");
            object cut=Path(r,b,"CutParameters","CutParameters");
            if(cut==null)cut=Path(r,b,"CuttingParameters","CuttingParameters");
            if(cut==null)r.Note("Cut parameter builder unavailable for this operation");
            Field(r,cut,"PartStock","PartStock","Value"); Field(r,cut,"WallStock","WallStock","Value"); Field(r,cut,"FloorStock","FloorStock","Value"); Field(r,cut,"FloorSameAsPart","FloorSameAsPartStock");
            Field(r,cut,"Tolerance0","Tolerances","Value0"); Field(r,cut,"Tolerance1","Tolerances","Value1");
            Field(r,cut,"TurnRadialStock","TurnPartStock","Radial","Value"); Field(r,cut,"TurnFaceStock","TurnPartStock","Face","Value");
        }
        catch(Exception e){r.Note("Operation builder: "+Error(e));}
        finally{Destroy(r,b,"Operation builder");}
    }
    // Explicit factory map from the uploaded 2512 inventory. No guessed UF parameter IDs.
    private static string ToolFactory(string type,string sub)
    {
        switch(type){case "Mill":return "CreateMillToolBuilder";case "Turn":return "CreateTurnToolBuilder";case "Groove":return "CreateGrooveToolBuilder";case "Thread":return "CreateThreadToolBuilder";case "Barrel":return "CreateBarrelToolBuilder";case "Tcutter":return "CreateTToolBuilder";case "Form":return "CreateFormToolBuilder";case "MillForm":return "CreateMillFormToolBuilder";}
        if(type!="Drill")return null;
        switch(sub){case "DrillStandard":return "CreateDrillStdToolBuilder";case "DrillCenterBell":return "CreateDrillCenterBellToolBuilder";case "DrillCountersink":return "CreateDrillCtskToolBuilder";case "DrillSpotFace":return "CreateDrillSpotfaceToolBuilder";case "DrillSpotDrill":return "CreateDrillSpotdrillToolBuilder";case "DrillBore":return "CreateDrillBoreToolBuilder";case "DrillReam":return "CreateDrillReamerToolBuilder";case "DrillCounterbore":return "CreateDrillCounterboreToolBuilder";case "DrillTap":return "CreateDrillTapToolBuilder";case "DrillBurnishing":return "CreateDrillBurnishingToolBuilder";case "DrillThreadMill":return "CreateDrillThreadMillToolBuilder";case "DrillBackSpotFace":return "CreateDrillBackSpotfacingToolBuilder";case "DrillStep":return "CreateDrillStepToolBuilder";case "DrillCore":return "CreateDrillCoreToolBuilder";case "DrillBackBore":return "CreateDrillBackBoreToolBuilder";case "DrillBackCountersink":return "CreateDrillBackCountersinkTool";case "DrillBoringBar":return "CreateDrillBoringBarTool";case "DrillChamferBoringBar":return "CreateDrillChamferBoringBarTool";default:return null;}
    }
    private static Row ReadTool(CAM.Tool tool,CAM.CAMSetup setup,bool extended=false)
    {
        Row r=new Row(); Builder b=null;
        Direct(r,"Tool",()=>tool.Name);
        try{
            CAM.Tool.Types t; CAM.Tool.Subtypes s; tool.GetTypeAndSubtype(out t,out s); r.Set("ToolType",t+" / "+s);
            string factory=ToolFactory(t.ToString(),s.ToString());
            if(factory==null){r.Note("Tool type not yet mapped: "+t+" / "+s);return r;}
            object groups=setup.CAMGroupCollection;
            MethodInfo m=groups.GetType().GetMethod(factory,new Type[]{typeof(CAM.CAMObject)});
            if(m==null){r.Note("Tool factory unavailable: "+factory);return r;}
            b=m.Invoke(groups,new object[]{tool}) as Builder;
            if(b==null){r.Note("Tool builder unavailable: "+factory);return r;}
            r.Set("ToolBuilder",b.GetType().Name);
            Field(r,b,"ToolNo","TlNumberBuilder","Value"); Field(r,b,"Diameter","TlDiameterBuilder","Value"); Field(r,b,"FluteLength","TlFluteLnBuilder","Value"); Field(r,b,"ToolHeight","TlHeightBuilder","Value"); Field(r,b,"CornerRadius","TlLowCorRadBuilder","Value"); Field(r,b,"Flutes","TlNumFlutesBuilder","Value"); Field(r,b,"NoseRadius","NoseRadiusBuilder","Value"); Field(r,b,"HolderLength","HolderLengthBuilder","Value");
            if(extended)ReadToolExtras(r,b);
        }catch(Exception e){r.Note("Tool builder: "+Error(e));}finally{Destroy(r,b,"Tool builder");}return r;
    }
    // Extended fields are independent of the edit pilot; unsupported properties stay blank.
    private static readonly string[] ExtraToolKeys={"Channel","CatalogNumber","LibraryReference","Description","Material","HolderNumber","HolderDescription","HolderLibraryReference","MillingHolderDescription","MillingHolderReference","HolderSections","HolderOffset","ShankDiameter","ShankDescription","ShankReference","MountZ","OffsetZ","AdjustRegister","CutcomRegister","CoolantThrough","Direction","ManualChange","Pitch","TapHolder","ThreadForm","InsertShape","InsertLength","InsertWidth","InsertThickness","HolderHand","HolderStyle","HolderUse","MaxDepth","MaxDepthEnabled","MaxReach","MaxReachEnabled","ExtraNotes"};
    private static readonly string[] ExtraToolTR={"Kanal","Katalog no","Kütüphane referansı","Açıklama","Takım malzemesi","Tutucu no","Tutucu açıklaması","Tutucu kütüphane ref.","Freze tutucu açıklaması","Freze tutucu ref.","Tutucu kesit sayısı","Tutucu ofseti","Sap çapı","Sap açıklaması","Sap referansı","Montaj Z","Ofset Z","Adjust register (NX)","Cutcom register (NX)","İçten soğutma","Dönüş yönü","Manuel takım değişimi","Adım (NX ham)","Kılavuz tutucusu","Diş form yöntemi","Insert şekli","Insert boyu","Insert eni","Insert kalınlığı","Tutucu yönü","Tutucu stili","Tutucu kullanımı","Maks. derinlik","Maks. derinlik etkin","Maks. erişim","Maks. erişim etkin","Ek okuma notları"};
    private static void ReadToolExtras(Row r,Builder b)
    {
        Row e=new Row();
        string[,] direct={{"Channel","ChannelName"},{"CatalogNumber","TlCtlgNum"},{"LibraryReference","TlLibref"},{"Description","TlDescription"},{"HolderDescription","HolderDescription"},{"HolderLibraryReference","HolderLibraryReference"},{"MillingHolderDescription","TlHolderDescription"},{"MillingHolderReference","TlHolderLibref"},{"Direction","TlDirection"},{"ManualChange","TlManualToolChange"},{"TapHolder","TlTapHolderType"},{"ThreadForm","TlThreadFormMethod"},{"InsertShape","InsertShape"},{"HolderHand","HolderHand"},{"HolderStyle","HolderStyle"},{"HolderUse","HolderUse"},{"MaxDepthEnabled","MaxDepthToggle"},{"MaxReachEnabled","MaxToolReachToggle"}};
        for(int i=0;i<direct.GetLength(0);i++)Field(e,b,direct[i,0],direct[i,1]);
        string[,] nested={{"HolderNumber","TlHolderNumberBuilder"},{"ShankDiameter","TlShankDiaBuilder"},{"ShankDescription","ShankDescription"},{"ShankReference","ShankLibraryReference"},{"MountZ","TlZMountBuilder"},{"OffsetZ","TlZOffsetBuilder"},{"AdjustRegister","TlAdjRegBuilder"},{"CutcomRegister","TlCutcomRegBuilder"},{"Pitch","TlPitchBuilder"},{"InsertLength","InsertLengthBuilder"},{"InsertWidth","InsertWidthBuilder"},{"InsertThickness","ThicknessBuilder"},{"MaxDepth","MaxDepthBuilder"},{"MaxReach","MaxToolReachBuilder"}};
        for(int i=0;i<nested.GetLength(0);i++)Field(e,b,nested[i,0],nested[i,1],"Value");
        Field(e,b,"HolderSections","HolderSectionBuilder","NumberOfSections");Field(e,b,"HolderOffset","HolderSectionBuilder","TlHolderOffsetBuilder","Value");
        if(b is CAM.DrillToolBuilder)Field(e,b,"CoolantThrough","TlCoolantThro");else Field(e,b,"CoolantThrough","CoolantThrough");
        CAM.ToolBuilder tb=b as CAM.ToolBuilder;if(tb!=null)Direct(e,"Material",()=>tb.GetMaterial());
        foreach(var kv in e.V)r.V[kv.Key]=kv.Value;
        r.Set("ExtraNotes",string.Join(" | ",e.Notes.ToArray()));
    }
    private static Row ReadOp(CAM.Operation op,CAM.CAMSetup setup,Dictionary<Tag,Row> tools,bool extended=false)
    {
        Row r=new Row(); r.OpTag=op.Tag;
        Direct(r,"Operation",()=>op.Name); Direct(r,"Type",()=>op.GetNameOfType()); Direct(r,"Status",()=>op.GetStatus()); Direct(r,"PathExists",()=>op.AskPathExists());
        Direct(r,"Program",()=>GroupName(op.ParentProgramOrder)); Direct(r,"Method",()=>GroupName(op.ParentMachineMethod)); Direct(r,"Geometry",()=>GroupName(op.ParentGeometry));
        CAM.NCGroup group=Read(r,"ParentMachineTool",()=>op.ParentMachineTool) as CAM.NCGroup;
        Direct(r,"Tool",()=>GroupName(group));
        CAM.Tool tool=group as CAM.Tool;
        if(tool!=null){Row t;if(!tools.TryGetValue(tool.Tag,out t)){t=ReadTool(tool,setup,extended);t.ToolId=tools.Count+1;tools.Add(tool.Tag,t);}r.ToolId=t.ToolId;foreach(var kv in t.V)r.V[kv.Key]=kv.Value;foreach(string n in t.Notes)r.Note(n);}
        else r.Note("Parent machine tool is not a CAM.Tool (unassigned or group)");
        Direct(r,"TimeRaw",()=>op.GetToolpathTime()); Direct(r,"CutTimeRaw",()=>op.GetToolpathCuttingTime()); Direct(r,"LengthRaw",()=>op.GetToolpathLength()); Direct(r,"CutLengthRaw",()=>op.GetToolpathCuttingLength());
        Ratio(r,"TimeRaw","CutTimeRaw","CutTimePct"); Ratio(r,"LengthRaw","CutLengthRaw","CutLengthPct");
        ReadParameters(r,op,setup); r.Set("Notes",string.Join(" | ",r.Notes.ToArray())); return r;
    }
    private static string H(string s){return (s??"").Replace("&","&amp;").Replace("<","&lt;").Replace(">","&gt;").Replace("\"","&quot;").Replace("'","&#39;");}
    private static string Total(List<Row> rows,string key){double sum=0;int n=0;foreach(Row r in rows){double? d=Number(r,key);if(d.HasValue){sum+=d.Value;n++;}}return n==0?"—":sum.ToString("0.###",Inv)+" ("+n+"/"+rows.Count+")";}
    private static void Report(string file,List<Row> rows,string units,string release,int tools)
    {
        StringBuilder h=new StringBuilder(); h.Append(HtmlStart);
        h.Append("<div class='meta'>NX "+H(release)+" · CLR "+H(Environment.Version.ToString())+" · Part units: "+H(units)+" · "+H(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"))+"</div>");
        int notes=0, regen=0;foreach(Row r in rows){if(r.Notes.Count>0)notes++;if(r.Get("Status")=="Regen")regen++;}
        h.Append("<section class='metrics'>"); string[] labs={"Operasyon / Operations","Okunan takım / Tools","Ham süre / Raw time","Regen","Notlu satır / Rows with notes"};string[] vals={rows.Count.ToString(),tools.ToString(),Total(rows,"TimeRaw"),regen.ToString(),notes.ToString()};for(int i=0;i<labs.Length;i++)h.Append("<article><small>"+H(labs[i])+"</small><strong>"+H(vals[i])+"</strong></article>"); h.Append("</section>");
        h.Append("<div class='controls'><input id='q' placeholder='Ara / Search'><select id='status'><option value=''>All statuses</option>"); List<string> statuses=new List<string>();foreach(Row r in rows){string status=r.Get("Status");if(status!=""&&!statuses.Contains(status))statuses.Add(status);}statuses.Sort(StringComparer.Ordinal);foreach(string st in statuses)h.Append("<option>"+H(st)+"</option>");h.Append("</select><button id='lang'>EN</button><button id='cols'>Tüm sütunlar / All columns</button><button id='csv'>CSV</button><span id='count'></span></div><div class='table'><table id='ops'><thead><tr>");
        for(int i=0;i<Keys.Length;i++)h.Append("<th data-en='"+H(Keys[i])+"' data-tr='"+H(TR[i])+"'>"+H(TR[i])+"</th>");h.Append("</tr></thead><tbody>");foreach(Row r in rows){h.Append("<tr tabindex='0' data-tool-id='"+r.ToolId.ToString(Inv)+"'>");foreach(string k in Keys)h.Append("<td>"+H(r.Get(k))+"</td>");h.Append("</tr>");}h.Append("</tbody></table></div><section id='detail' aria-live='polite'></section>");h.Append(ExtraPanel);h.Append(HtmlEnd);File.WriteAllText(file,h.ToString(),new UTF8Encoding(true));
    }
    private const string HtmlStart=@"<!doctype html><html lang='tr'><head><meta charset='utf-8'><meta name='viewport' content='width=device-width, initial-scale=1'><meta http-equiv='Content-Security-Policy' content=""default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; base-uri 'none'; form-action 'none'""><title>Tibet NX | Operation Manager</title><style>*{box-sizing:border-box}body{margin:0;background:#111b27;color:#e5edf5;font:14px Segoe UI,Arial,sans-serif;padding:24px}h1{margin:0;font-size:26px}small,.meta{color:#a5b8ca}.meta{margin:10px 0}.notice{background:#233342;padding:14px;border-left:4px solid #dfaf55;margin:12px 0;line-height:1.5}.metrics{display:grid;grid-template-columns:repeat(auto-fit,minmax(140px,1fr));gap:10px;margin:16px 0}article{background:#203042;border:1px solid #354659;padding:12px;border-radius:7px}strong{display:block;font-size:22px;margin-top:6px}.controls{display:flex;flex-wrap:wrap;gap:8px;margin:16px 0;align-items:center}input,select,button{background:#26394c;color:#e7f0f8;border:1px solid #547087;border-radius:4px;padding:9px}button,th{cursor:pointer}input{min-width:230px;flex:1}.table{max-height:58vh;overflow:auto;border:1px solid #364b5c}table{border-collapse:collapse;min-width:100%;white-space:nowrap}th{position:sticky;top:0;background:#29445c;text-align:left;z-index:1}th,td{padding:8px 10px;border-bottom:1px solid #324153}td:empty:after{content:'—';color:#8292a0}tbody tr:nth-child(even){background:#172535}tbody tr:hover,tbody tr:focus{background:#31516a;outline:none}.selected{background:#31516a!important}#detail{margin-top:15px;display:grid;grid-template-columns:repeat(auto-fit,minmax(215px,1fr));gap:8px}#detail div{background:#203042;padding:10px;overflow-wrap:anywhere}#detail b{display:block;color:#9bb4cc;margin-bottom:5px}.hidden{display:none!important}h2{grid-column:1/-1;font-size:18px}.extra{margin-top:24px;border-top:1px solid #354659;padding-top:8px}.extra p{color:#a5b8ca;line-height:1.5}.compact{max-height:32vh}.extra h2{margin-top:24px}#audit p{margin:4px 0}#feedPct{flex:0;min-width:80px;width:100px}</style></head><body><header><h1>TIBET NX <small>v0.22</small></h1><small>OPERATION &amp; TOOL MANAGER · LOCAL SNAPSHOT · READ ONLY</small></header><p class='notice' id='notice'>Yerel CAM anlık görüntüsü; NX ile canlı bağlantı yok. Boş hücre = okunamadı / desteklenmiyor / geçersiz. Ham süre, uzunluk, Vc, tolerans indeksleri ve spindle modu NX ekranından doğrulanmalı. FeedUnit NX enum değeridir; değerleri NC koduna doğrudan aktarmayın. Bu rapor simülasyon veya üretim onayı değildir. Kurum dışına izinsiz aktarmayın.</p>";
    private const string ExtraPanel=@"<section class='extra'><h2>Takım yöneticisi / Tool manager</h2><p>Her satır farklı bir NX takım nesnesidir. Aynı numara birden fazla nesnede bulunabilir; kanal ve magazin bilgisi doğrulanmadan hata sayılmaz. / One row per NX tool object. Repeated numbers require context.</p><div class='table compact'><table id='toolSummary'><thead><tr><th>Takım / Tool</th><th>No</th><th>Tip / Type</th><th>Çap / Diameter</th><th>Operasyon / Ops</th><th>Ham süre / Raw time (coverage)</th><th>Not / Note</th></tr></thead><tbody></tbody></table></div><h2>Kontrol / Review</h2><p>Yalnızca inceleme işaretleri; simülasyon veya üretim onayı değildir. / Review flags only, not validation.</p><div id='audit'></div><h2>İlerleme önizlemesi / Feed preview</h2><p>Yalnızca üst tablodaki filtreye uyan operasyonlar. Mevcut NX değerine yüzde uygular; NX'e yazmaz. Yalnızca Complete ve yolu mevcut standart Mill5 freze operasyonları; delik, kılavuz, silindirik, pah ve diğer özel işlemler hariç. Kalıtımlı, ifadeli, geçersiz veya belirsiz birimli değerler atlanır. / Allowlisted standard milling only. Arithmetic preview, never written to NX.</p><div class='controls'><label for='feedPct'>Değişim / Change (%)</label><input id='feedPct' type='number' min='-90' max='100' step='1' value='0'><button id='preview'>Önizle / Preview</button><span id='previewCount'></span></div><div class='table compact'><table id='previewTable'><thead><tr><th>Operasyon / Operation</th><th>Eski / Old</th><th>Yeni / New</th><th>NX FeedUnit</th><th>Not / Note</th></tr></thead><tbody></tbody></table></div></section><section class='extra'><h2>Nominal kesme parametreleri / Nominal cutting data</h2><p>Yalnızca metrik parçada, PerMinute modunda ve tanımlı takım çapı/devir/ağız sayısı ile nominal hesap. Efektif çap, talaş incelmesi, kinematik ve gerçek kesme koşulları hesaba katılmaz. Drill için Fz yerine fn gösterilir; kılavuz için fn yalnızca kinematik oran olarak gösterilir. Farklar hata veya düzeltme talimatı değildir. / Nominal calculations, not machining recommendations.</p><div id='engineeringCount'></div><div class='table compact'><table id='engineering'><thead><tr><th>Operation</th><th>Vc API (raw)</th><th>Vc nominal m/min</th><th>Fz API (raw)</th><th>Fz nominal mm/tooth</th><th>fn mm/rev</th><th>Review</th></tr></thead><tbody></tbody></table></div><h2>Süre Pareto / Time Pareto</h2><p>Ham süre ile sıralama; toplam, gerçek çevrim süresi değildir. / Raw time ranking, not actual cycle time.</p><div class='table compact'><table id='pareto'><thead><tr><th>Operation</th><th>Raw time</th><th>Share %</th><th>Cumulative %</th></tr></thead><tbody></tbody></table></div><h2>Mühendislik hesaplayıcısı / Engineering calculator</h2><p>Bağımsız metrik hesap; NX'e yazmaz. / Independent metric calculation; never writes to NX.</p><div class='controls'><label>Diameter mm <input id='calcD' type='number' min='0' step='any' value='10'></label><label>RPM <input id='calcN' type='number' min='0' step='any' value='3000'></label><label>Feed mm/min <input id='calcF' type='number' min='0' step='any' value='1000'></label><label>Teeth <input id='calcZ' type='number' min='1' step='1' value='2'></label><button id='calc'>Calculate / Hesapla</button></div><p id='calcResult' aria-live='polite'></p><div class='controls'><label>Workpiece diameter mm <input id='rotD' type='number' min='0' step='any' value='2000'></label><label>Tangential feed mm/min <input id='rotF' type='number' min='0' step='any' value='500'></label><button id='rotCalc'>Calculate / Hesapla</button></div><p id='rotResult' aria-live='polite'></p><p>Sabit yarıçaplı saf döner hareket için geometrik sonuç; NC F kelimesi değildir. TCP, eşzamanlı doğrusal eksen, post ve kontrol ünitesi ayrıca doğrulanmalıdır. / Pure rotation at fixed radius, not an NC F word.</p></section>";
    private const string HtmlEnd=@"<script>'use strict'; const table=document.getElementById('ops'), head=Array.from(table.tHead.rows[0].cells), body=table.tBodies[0], rows=Array.from(body.rows); let en=false,all=false,selected=null,sortIndex=-1,asc=true; const basic=[0,1,2,3,7,9,10,17,20,21,34,35,38,42]; const q=document.getElementById('q'),status=document.getElementById('status'); function filter(){let n=0;const term=q.value.toLocaleLowerCase(); for(const r of rows){const show=(!term||r.textContent.toLocaleLowerCase().includes(term))&&(!status.value||r.cells[2].textContent===status.value);r.hidden=!show;if(show)n++;}document.getElementById('count').textContent=n+' / '+rows.length;}function columns(){head.forEach((h,i)=>h.classList.toggle('hidden',!all&&!basic.includes(i)));rows.forEach(r=>Array.from(r.cells).forEach((c,i)=>c.classList.toggle('hidden',!all&&!basic.includes(i))));}function details(r){if(selected)selected.classList.remove('selected');selected=r;r.classList.add('selected');const root=document.getElementById('detail');root.replaceChildren();const title=document.createElement('h2');title.textContent=r.cells[0].textContent;root.append(title);head.forEach((h,i)=>{const d=document.createElement('div'),b=document.createElement('b'),v=document.createElement('span');b.textContent=h.textContent;v.textContent=r.cells[i].textContent||'—';d.append(b,v);root.append(d);});}q.oninput=filter;status.onchange=filter;document.getElementById('cols').onclick=()=>{all=!all;columns();};document.getElementById('lang').onclick=()=>{en=!en;head.forEach(h=>h.textContent=en?h.dataset.en:h.dataset.tr);document.getElementById('lang').textContent=en?'TR':'EN';document.getElementById('notice').textContent=en?'Local CAM snapshot, not a live NX connection. Blank means unavailable, unsupported or invalid. Raw units, tolerance indices and spindle mode require verification in NX. FeedUnit is the NX enum. Do not transfer directly to NC code. Not a simulation or release approval. Keep data within authorized systems.':'Yerel CAM anlık görüntüsü; NX ile canlı bağlantı yok. Boş hücre = okunamadı / desteklenmiyor / geçersiz. Ham birimler, tolerans indeksleri ve spindle modu doğrulanmalı. FeedUnit NX enum değeridir. NC koduna doğrudan aktarmayın. Üretim onayı değildir. Kurum dışına izinsiz aktarmayın.';if(selected)details(selected);};rows.forEach(r=>{r.onclick=()=>details(r);r.onkeydown=e=>{if(e.key==='Enter')details(r);};});head.forEach((h,i)=>h.onclick=()=>{asc=sortIndex===i?!asc:true;sortIndex=i;rows.sort((a,b)=>{const x=a.cells[i].textContent,y=b.cells[i].textContent;if(!x||!y)return !x&&!y?0:!x?1:-1;const v=Number(x),w=Number(y);return (Number.isFinite(v)&&Number.isFinite(w)?v-w:x.localeCompare(y,undefined,{numeric:true}))*(asc?1:-1);});rows.forEach(r=>body.append(r));});function csvCell(s){if(/^[\s]*[=+\-@]/.test(s)&&!/^[-+]?\d+(\.\d+)?([eE][-+]?\d+)?$/.test(s))s=String.fromCharCode(39)+s;const d=String.fromCharCode(34);return d+s.split(d).join(d+d)+d;}document.getElementById('csv').onclick=()=>{const lines=[head.map(h=>csvCell(h.dataset.en)).join(';'),...rows.filter(r=>!r.hidden).map(r=>Array.from(r.cells).map(c=>csvCell(c.textContent)).join(';'))];const url=URL.createObjectURL(new Blob(['\ufeff'+lines.join('\r\n')],{type:'text/csv;charset=utf-8'}));const a=document.createElement('a');a.href=url;a.download='TibetNX_operations.csv';a.click();setTimeout(()=>URL.revokeObjectURL(url),1000);};columns();filter();
function finite(s){if(s.trim()==='')return null;const x=Number(s);return Number.isFinite(x)?x:null;}
function previewValue(old,unit,inherited,expression,pct){const value=finite(old);if(value===null||value<=0)return [null,'Invalid / missing feed'];if(unit!=='PerMinute')return [null,'Unsupported feed unit'];if(inherited.toLowerCase()!=='false')return [null,'Inherited or unknown'];if(expression.trim()!=='')return [null,'Expression: review manually'];if(!Number.isFinite(pct)||pct< -90||pct>100)return [null,'Percentage out of range'];const next=value*(1+pct/100);return Number.isFinite(next)&&next>0?[next,'Preview only']:[null,'Invalid result'];}
function cellValue(r,k){return r.cells[head.findIndex(h=>h.dataset.en===k)].textContent;}
function addRow(body,values){const r=document.createElement('tr');values.forEach(v=>{const d=document.createElement('td');d.textContent=v===null?'—':String(v);r.append(d);});body.append(r);}
function summary(){const groups=new Map(),numbers=new Map();let unknown=0;for(const r of rows){const id=r.dataset.toolId;if(id==='0'){unknown++;continue;}if(!groups.has(id))groups.set(id,[]);groups.get(id).push(r);}for(const [id,g] of groups){const n=finite(cellValue(g[0],'ToolNo'));if(n!==null&&n>0){if(!numbers.has(n))numbers.set(n,[]);numbers.get(n).push(id);}}const dest=document.getElementById('toolSummary').tBodies[0];dest.replaceChildren();for(const [id,g] of groups){const first=g[0],n=finite(cellValue(first,'ToolNo')),times=g.map(r=>finite(cellValue(r,'TimeRaw'))).filter(v=>v!==null&&v>=0);const t=times.length?times.reduce((a,b)=>a+b,0).toFixed(3)+' ('+times.length+'/'+g.length+')':'—';addRow(dest,[cellValue(first,'Tool'),cellValue(first,'ToolNo'),cellValue(first,'ToolType'),cellValue(first,'Diameter'),g.length,t,n!==null&&numbers.has(n)&&numbers.get(n).length>1?'Repeated number / Numara tekrarı':'']);}const flags=[['No resolved tool / Takım çözümlenemedi',unknown],['Tool number shared across objects / Paylaşılan takım no',Array.from(numbers.values()).filter(g=>g.length>1).length],['PathExists=False',rows.filter(r=>cellValue(r,'PathExists').toLowerCase()==='false').length],['PathExists unknown / Bilinmiyor',rows.filter(r=>!['true','false'].includes(cellValue(r,'PathExists').toLowerCase())).length],['Regen status',rows.filter(r=>cellValue(r,'Status')==='Regen').length],['Repost status',rows.filter(r=>cellValue(r,'Status')==='Repost').length],['Read notes / Okuma notu',rows.filter(r=>cellValue(r,'Notes')!=='').length]];const audit=document.getElementById('audit');audit.replaceChildren();for(const [label,n] of flags){const p=document.createElement('p');p.textContent=label+': '+n;audit.append(p);}}
function clearPreview(){document.getElementById('previewTable').tBodies[0].replaceChildren();document.getElementById('previewCount').textContent='';}
function preview(){clearPreview();const input=document.getElementById('feedPct'),pct=input.valueAsNumber;const status=document.getElementById('previewCount');if(!Number.isFinite(pct)||pct< -90||pct>100){status.textContent='Enter -90 to 100 / -90 ile 100 arası girin';return;}const dest=document.getElementById('previewTable').tBodies[0];let count=0,total=0;for(const r of rows.filter(r=>!r.hidden)){total++;const old=cellValue(r,'CutFeed'),unit=cellValue(r,'FeedUnit');const [v,note]=document.querySelector('.meta').textContent.includes('Part units: Millimeters ·')&&cellValue(r,'Notes')===''&&previewEligibility(cellValue(r,'Type'),cellValue(r,'ToolType'),cellValue(r,'Status'),cellValue(r,'PathExists'))?previewValue(old,unit,cellValue(r,'FeedInherited'),cellValue(r,'FeedExpression'),pct):[null,'Excluded: special operation/tool or path status'];if(v!==null)count++;addRow(dest,[cellValue(r,'Operation'),old,v===null?null:Number(v.toPrecision(10)),unit,note]);}status.textContent=count+' / '+total+' calculated / hesaplandı';}
document.getElementById('preview').onclick=preview;document.getElementById('feedPct').oninput=clearPreview;q.addEventListener('input',clearPreview);status.addEventListener('change',clearPreview);summary();
function previewEligibility(type,tool,status,path){return ['Adaptive Milling','Planar Milling','Planar Roughing','Z-Level Milling'].includes(type)&&tool==='Mill / Mill5'&&status==='Complete'&&path.toLowerCase()==='true';}
function nominal(d,n,f,z){if(![d,n,f].every(x=>typeof x==='number'&&Number.isFinite(x)&&x>0))return null;const vc=Math.PI*d*n/1000,fn=f/n,fz=Number.isSafeInteger(z)&&z>0?fn/z:null;if(!Number.isFinite(vc)||!Number.isFinite(fn)||(fz!==null&&!Number.isFinite(fz)))return null;return {vc,fn,fz};}
function rotary(d,f){if(![d,f].every(x=>typeof x==='number'&&Number.isFinite(x)&&x>0))return null;const result=360*f/(Math.PI*d);return Number.isFinite(result)&&result>0?result:null;}
function differs(a,b,abs){return a!==null&&b!==null&&Math.abs(a-b)>Math.max(abs,Math.abs(b)*0.005);}
function fmt(v){return v===null?'—':Number(v.toPrecision(7));}
function engineering(){const metric=document.querySelector('.meta').textContent.includes('Part units: Millimeters ·');const dest=document.getElementById('engineering').tBodies[0];dest.replaceChildren();let reviewed=0,flags=0;for(const r of rows){const c=k=>cellValue(r,k), type=c('ToolType'),mill=type==='Mill / Mill5',drill=type.startsWith('Drill / ');const a=metric&&c('FeedUnit')==='PerMinute'&&(mill||drill)?nominal(finite(c('Diameter')),finite(c('RPM')),finite(c('CutFeed')),mill?finite(c('Flutes')):null):null;const v=finite(c('SurfaceSpeedRaw')),z=finite(c('FeedPerToothRaw'));let notes=[];if(a){reviewed++;if(differs(v,a.vc,0.01))notes.push('Vc reference differs');if(mill&&differs(z,a.fz,0.00001))notes.push('Fz reference differs');if(notes.length)flags++;if(drill)notes.push(type.includes('DrillTap')?'Tap: pitch/synchronism review':'Drill: fn; API Fz not compared');}else notes.push('Not applicable / unknown units or tool');addRow(dest,[c('Operation'),c('SurfaceSpeedRaw'),a?fmt(a.vc):null,c('FeedPerToothRaw'),a?fmt(a.fz):null,a?fmt(a.fn):null,notes.join(' | ')]);}document.getElementById('engineeringCount').textContent=reviewed+' / '+rows.length+' nominal checks; '+flags+' reference differences (0.5% or absolute tolerance).';}
function pareto(){const valid=rows.map(r=>[cellValue(r,'Operation'),finite(cellValue(r,'TimeRaw'))]).filter(x=>x[1]!==null&&x[1]>=0).sort((a,b)=>b[1]-a[1]);const total=valid.reduce((a,x)=>a+x[1],0);const dest=document.getElementById('pareto').tBodies[0];dest.replaceChildren();if(!(total>0)||!Number.isFinite(total))return;let cum=0;for(const [name,time] of valid){cum+=time;addRow(dest,[name,fmt(time),(100*time/total).toFixed(2),(100*cum/total).toFixed(2)]);}}
function calcRun(){const x=id=>document.getElementById(id).valueAsNumber;const z=x('calcZ'),a=nominal(x('calcD'),x('calcN'),x('calcF'),z);document.getElementById('calcResult').textContent=a&&a.fz!==null?'Vc = '+fmt(a.vc)+' m/min | fn = '+fmt(a.fn)+' mm/rev | fz = '+fmt(a.fz)+' mm/tooth':'Invalid positive inputs / Geçersiz giriş';}
function rotRun(){const a=rotary(document.getElementById('rotD').valueAsNumber,document.getElementById('rotF').valueAsNumber);document.getElementById('rotResult').textContent=a===null?'Invalid positive inputs / Geçersiz giriş':fmt(a)+' deg/min | '+fmt(a/360)+' rev/min';}
document.getElementById('calc').onclick=calcRun;document.getElementById('rotCalc').onclick=rotRun;engineering();pareto();calcRun();rotRun();
</script></body></html>";
    // Optional modal Windows Forms dashboard. No compile-time WinForms references.
    // Read-only unless the user explicitly confirms a restricted test edit.
    private sealed class Dashboard
    {
        private readonly Assembly forms;
        private readonly List<Row> rows;
        private readonly List<Row> visible = new List<Row>();
        private readonly string units, release, file;
        private readonly Tag originalPart;
        private readonly string startupNotice;
        public bool ReloadRequested;
        public string ReloadNotice="";
        private object editList, editValue, editConsent, editInfo, editApply;
        private readonly List<Row> editable=new List<Row>();
        private object form, opsList, opsDetail, search, status, toolsList, toolsDetail, filterMode, previewInput, previewTable, previewStatus;
        private bool en, changeLanguage;
        private object sidebar, navScroll, pageTitle, pageSubtitle;
        private readonly List<object> pages = new List<object>();
        private readonly List<object> navButtons = new List<object>();
        private readonly List<string> pageNames = new List<string>();
        private object themeFont, headingFont, metricFont, smallFont, headerFont, sectionFont;
        private const int Background=0x10161D, Surface=0x18212B, Ink=0xE8EFF5, Muted=0xA2B1BF, Line=0x2A3946, Navy=0x131D26, NavText=0xBCCBD6, Blue=0x40D9C7, Pale=0x223942;
        private const int Active=0x213F45, Primary=0x185B58, Good=0x67D8AA, Warn=0xF2BB70;
        private readonly List<IDisposable> uiAssets=new List<IDisposable>();
        private readonly List<object> navMarkers=new List<object>();
        private object[] iconImages;
        private object logoImage, rowImageList;
        private MethodInfo fillRectMethod, renderTextMethod;
        private Type brushType;
        private object textFlags;
        private static readonly string[] IconData={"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"};
        private const string LogoData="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";
        private const string RowSizeData="iVBORw0KGgoAAAANSUhEUgAAAAEAAAAcCAYAAACgXdXMAAAADElEQVR4nGNgGDwAAACMAAGC8XuLAAAAAElFTkSuQmCC";
        private readonly List<Row> unique = new List<Row>();
        private readonly List<Row> visibleTools = new List<Row>();
        private readonly string inventoryStatus;
        private object toolSearch,toolFilter,toolCount;
        public Dashboard(List<Row> data,string u,string rel,string report,Tag partTag,string notice,List<Row> inventory,string inventoryNotice)
        {
            rows=data;units=u;release=rel;file=report;originalPart=partTag;startupNotice=notice;
            foreach(Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                if(a.GetName().Name=="System.Windows.Forms"){forms=a;break;}
            if(forms==null)forms=Assembly.Load("System.Windows.Forms");
            unique.AddRange(inventory);inventoryStatus=inventoryNotice;
        }
        private string T(string tr,string eng){return en?eng:tr;}
        private object New(string type){return Activator.CreateInstance(forms.GetType("System.Windows.Forms."+type,true));}
        private static object Get(object o,string n){return o.GetType().GetProperty(n).GetValue(o,null);}
        private static void Put(object o,string n,object v){o.GetType().GetProperty(n).SetValue(o,v,null);}
        private static void EnumSet(object o,string n,string v){PropertyInfo p=o.GetType().GetProperty(n);p.SetValue(o,Enum.Parse(p.PropertyType,v),null);}
        private static void Call0(object o,string n){o.GetType().GetMethod(n,Type.EmptyTypes).Invoke(o,null);}
        private static void Event(object o,string n,EventHandler h){o.GetType().GetEvent(n).AddEventHandler(o,h);}
        private static void Add(object collection,object value)
        {
            foreach(MethodInfo m in collection.GetType().GetMethods()){
                ParameterInfo[] p=m.GetParameters();if(m.Name=="Add"&&p.Length==1&&p[0].ParameterType.IsInstanceOfType(value)){m.Invoke(collection,new object[]{value});return;}}
            throw new InvalidOperationException("UI collection Add overload not available");
        }
        private static object ColorFor(object target,string property,int rgb)
        {
            Type t=target.GetType().GetProperty(property).PropertyType;
            return t.GetMethod("FromArgb",new Type[]{typeof(int),typeof(int),typeof(int)}).Invoke(null,new object[]{(rgb>>16)&255,(rgb>>8)&255,rgb&255});
        }
        private static void Color(object target,string property,int rgb){Put(target,property,ColorFor(target,property,rgb));}
        private static void Palette(object o,int bg,int fg){Color(o,"BackColor",bg);Color(o,"ForeColor",fg);}
        private static object MakeFont(object control,float size,bool bold)
        {
            Type t=Get(control,"Font").GetType();
            foreach(ConstructorInfo c in t.GetConstructors()){
                ParameterInfo[] a=c.GetParameters();if(a.Length==3&&a[0].ParameterType==typeof(string)&&a[1].ParameterType==typeof(float)&&a[2].ParameterType.IsEnum&&a[2].ParameterType.Name=="FontStyle")
                    return c.Invoke(new object[]{"Segoe UI",size,Enum.Parse(a[2].ParameterType,bold?"Bold":"Regular")});}
            throw new InvalidOperationException("Font constructor unavailable");
        }
        private object ImageAsset(object target,string data)
        {
            Type imageType=target.GetType().GetProperty("Image").PropertyType;
            MemoryStream stream=new MemoryStream(Convert.FromBase64String(data));
            try { object image=imageType.GetMethod("FromStream",new Type[]{typeof(Stream)}).Invoke(null,new object[]{stream});uiAssets.Add(stream);uiAssets.Add((IDisposable)image);return image; }
            catch {stream.Dispose();throw;}
        }
        private void LoadVisuals()
        {
            object sample=New("PictureBox");try{iconImages=new object[IconData.Length];for(int i=0;i<IconData.Length;i++)iconImages[i]=ImageAsset(sample,IconData[i]);logoImage=ImageAsset(sample,LogoData);
                object blank=ImageAsset(sample,RowSizeData);rowImageList=New("ImageList");uiAssets.Add((IDisposable)rowImageList);object size=Get(rowImageList,"ImageSize");Put(rowImageList,"ImageSize",Activator.CreateInstance(size.GetType(),new object[]{1,28}));EnumSet(rowImageList,"ColorDepth","Depth32Bit");Add(Get(rowImageList,"Images"),blank);
            }finally{((IDisposable)sample).Dispose();}
        }
        private void SetButtonIcon(object b,int index)
        {
            if(iconImages==null||index<0||index>=iconImages.Length)return;
            Put(b,"Image",iconImages[index]);EnumSet(b,"ImageAlign","MiddleLeft");EnumSet(b,"TextImageRelation","ImageBeforeText");
            object padding=Get(b,"Padding");Put(b,"Padding",Activator.CreateInstance(padding.GetType(),new object[]{10,0,5,0}));
        }
        private object Picture(object parent,object image,int x,int y,int w,int h)
        {object p=Control(parent,"PictureBox","",x,y,w,h);Put(p,"BackColor",Get(parent,"BackColor"));if(image!=null)Put(p,"Image",image);EnumSet(p,"SizeMode","CenterImage");return p;}
        private void TypedEvent(object o,string name,string method)
        {EventInfo e=o.GetType().GetEvent(name);MethodInfo m=GetType().GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance);e.AddEventHandler(o,Delegate.CreateDelegate(e.EventHandlerType,this,m));}
        private void FillRect(object sender,object graphics,object rectangle,int rgb)
        {
            if(brushType==null)brushType=graphics.GetType().Assembly.GetType("System.Drawing.SolidBrush",true);
            object brush=Activator.CreateInstance(brushType,new object[]{ColorFor(sender,"ForeColor",rgb)});
            try{if(fillRectMethod==null)fillRectMethod=graphics.GetType().GetMethod("FillRectangle",new Type[]{brushType.BaseType,rectangle.GetType()});fillRectMethod.Invoke(graphics,new object[]{brush,rectangle});}
            finally{((IDisposable)brush).Dispose();}
        }
        private void CellText(object sender,object graphics,object rect,string value,object font,int rgb)
        {
            Type rt=rect.GetType();int x=(int)Get(rect,"X"),y=(int)Get(rect,"Y"),w=(int)Get(rect,"Width"),h=(int)Get(rect,"Height");
            if(w<=14||h<=0)return;object inset=Activator.CreateInstance(rt,new object[]{x+8,y,Math.Max(1,w-16),h});
            if(renderTextMethod==null){Type tr=forms.GetType("System.Windows.Forms.TextRenderer",true);Type flags=forms.GetType("System.Windows.Forms.TextFormatFlags",true);textFlags=Enum.Parse(flags,"Left, VerticalCenter, SingleLine, EndEllipsis, NoPrefix, NoPadding, PreserveGraphicsClipping");foreach(MethodInfo m in tr.GetMethods()){ParameterInfo[] a=m.GetParameters();if(m.Name=="DrawText"&&a.Length==6&&a[0].ParameterType.IsInstanceOfType(graphics)&&a[1].ParameterType==typeof(string)&&a[2].ParameterType.IsInstanceOfType(font)&&a[3].ParameterType==rt&&a[5].ParameterType==flags){renderTextMethod=m;break;}}}
            if(renderTextMethod==null)throw new InvalidOperationException("TextRenderer overload unavailable");renderTextMethod.Invoke(null,new object[]{graphics,value,font,inset,ColorFor(sender,"ForeColor",rgb),textFlags});
        }
        private void DrawHeader(object sender,EventArgs e)
        {try{object g=Get(e,"Graphics"),r=Get(e,"Bounds");FillRect(sender,g,r,0x24323E);CellText(sender,g,r,(string)Get(Get(e,"Header"),"Text"),headerFont,0xD3E2EA);}catch{Put(e,"DrawDefault",true);}}
        private void DrawItem(object sender,EventArgs e)
        { // In Details view all cells are drawn by DrawSubItem; other views retain default drawing.
            if(Get(sender,"View").ToString()!="Details")Put(e,"DrawDefault",true);
        }
        private void DrawSubItem(object sender,EventArgs e)
        {try{object g=Get(e,"Graphics"),r=Get(e,"Bounds"),item=Get(e,"Item");bool selected=(bool)Get(item,"Selected");int row=(int)Get(e,"ItemIndex"),col=(int)Get(e,"ColumnIndex");string text=(string)Get(Get(e,"SubItem"),"Text");
                int bg=selected?Active:(row%2==0?Surface:0x1D2833);FillRect(sender,g,r,bg);
                int fg=selected?0xF5FFFC:Ink;if(text=="Complete"||text=="Ön aday"||text=="Preliminary candidate")fg=Good;else if(text=="Regen"||text=="Repost")fg=Warn;
                CellText(sender,g,r,text,col==0?headerFont:themeFont,fg);
            }catch{Put(e,"DrawDefault",true);}}
        private void EnableTableTheme(object v)
        {try{TypedEvent(v,"DrawColumnHeader","DrawHeader");TypedEvent(v,"DrawItem","DrawItem");TypedEvent(v,"DrawSubItem","DrawSubItem");if(rowImageList!=null)Put(v,"SmallImageList",rowImageList);Put(v,"OwnerDraw",true);Event(v,"SelectedIndexChanged",delegate{Call0(v,"Invalidate");});}catch{Put(v,"OwnerDraw",false);}}
        private static void Bounds(object o,int x,int y,int w,int h){o.GetType().GetMethod("SetBounds",new Type[]{typeof(int),typeof(int),typeof(int),typeof(int)}).Invoke(o,new object[]{x,y,w,h});}
        private object Control(object parent,string kind,string text,int x,int y,int w,int h)
        {
            object o=New(kind);Put(o,"Text",text);if(themeFont!=null)Put(o,"Font",themeFont);Bounds(o,x,y,w,h);Add(Get(parent,"Controls"),o);
            if(kind=="Label")Palette(o,Background,Ink);else if(kind=="TextBox"||kind=="ListView"||kind=="ComboBox"){Palette(o,Surface,Ink);if(kind=="ComboBox")EnumSet(o,"FlatStyle","Flat");}else if(kind=="Panel")Palette(o,Background,Ink);
            return o;
        }
        private object Label(object p,string text,int x,int y,int w,int h){object l=Control(p,"Label",text,x,y,w,h);Put(l,"BackColor",Get(p,"BackColor"));return l;}
        private void StyleButton(object b,int bg,int fg,bool nav)
        {
            Put(b,"UseVisualStyleBackColor",false);EnumSet(b,"FlatStyle","Flat");Palette(b,bg,fg);object flat=Get(b,"FlatAppearance");Put(flat,"BorderSize",0);Color(flat,"MouseOverBackColor",nav?0x28404A:0x277470);Color(flat,"MouseDownBackColor",nav?0x30535B:0x174C49);
            if(nav)EnumSet(b,"TextAlign","MiddleLeft");
        }
        private object Button(object p,string text,int x,int y,int w,EventHandler click)
        { return Button(p,text,x,y,w,36,click); }
        private object Button(object p,string text,int x,int y,int w,int h,EventHandler click)
        { object b=Control(p,"Button",text,x,y,w,h);StyleButton(b,Primary,0xF0FFFC,false);Event(b,"Click",click);return b; }
        private object Box(object p,string text,int x,int y,int w,int h,bool multi,bool readOnly)
        {
            object b=Control(p,"TextBox",text,x,y,w,h);Put(b,"Multiline",multi);Put(b,"ReadOnly",readOnly);EnumSet(b,"BorderStyle","FixedSingle");Palette(b,readOnly?0x151D25:Surface,Ink);if(multi){EnumSet(b,"ScrollBars","Vertical");Put(b,"WordWrap",true);Put(b,"Height",h);}return b;
        }
        private object Page(object host,string title)
        {
            object p=Control(host,"Panel","",0,0,(int)Get(host,"Width"),(int)Get(host,"Height"));Anchor(p,"Top, Bottom, Left, Right");Put(p,"Visible",false);Put(p,"AutoScroll",true);
            int i=pages.Count;pages.Add(p);pageNames.Add(title);
            object b=Button(navScroll,"  "+title,7,0,208,30,delegate{SelectPage(i);});SetButtonIcon(b,i);StyleButton(b,Navy,NavText,true);navButtons.Add(b);
            object marker=Control(navScroll,"Panel","",2,0,3,30);Palette(marker,Navy,Navy);navMarkers.Add(marker);return p;
        }
        private void OrganizeNavigation()
        {
            int[][] order={new int[]{0,1,2,3},new int[]{4,5,6,9,10},new int[]{8,11,12,13,7},new int[]{14}};
            string[] groups={T("ÇALIŞMA ALANI","WORKSPACE"),T("MÜHENDİSLİK","ENGINEERING"),T("ÜRETİM","MANUFACTURING"),T("KONTROLLÜ DÜZENLEME","CONTROLLED EDIT")};
            int y=1;for(int g=0;g<order.Length;g++){object label=Label(navScroll,groups[g],12,y,204,18);Put(label,"Font",smallFont);Color(label,"ForeColor",0x7796A7);y+=21;foreach(int i in order[g]){Bounds(navButtons[i],7,y,208,30);Bounds(navMarkers[i],2,y+3,3,24);y+=30;}y+=4;}
        }
        private void SelectPage(int index)
        {
            for(int i=0;i<pages.Count;i++){bool active=i==index;Put(pages[i],"Visible",active);StyleButton(navButtons[i],active?Active:Navy,active?0xE7FFF9:NavText,true);Put(navButtons[i],"Font",active?headerFont:themeFont);Palette(navMarkers[i],active?Blue:Navy,active?Blue:Navy);}
            Call0(pages[index],"BringToFront");Put(pageTitle,"Text",pageNames[index]);
            string[] tr={"Proje özeti ve süre dağılımı","Operasyon verileri ve filtreler","Takım envanteri ve detaylar","Nominal parametre karşılaştırmaları","Aritmetik F önizlemesi · NX'e yazılmaz","Frezeleme, tornalama ve kılavuz hesapları","Sabit yarıçap ve açısal hız hesapları","Yerel HTML raporu","Yerel tezgâh ve malzeme profilleri","İleri mühendislik hesapları","Parametre önizlemesi · NX'e yazılmaz","Yerel NC metin taraması","Setup belgeleri ve revizyon karşılaştırması","Şablon tabanlı proses taslağı","TEST · Sınırlı Planar Milling pilotu"};
            string[] eng={"Project overview and time distribution","Operation data and filters","Tool inventory and details","Nominal parameter comparisons","Arithmetic feed preview · no NX writes","Milling, turning and tapping calculations","Fixed radius and angular speed calculations","Local HTML report","Local machine and material profiles","Advanced engineering calculations","Parameter preview · no NX writes","Local NC text review","Setup documentation and revision comparison","Template-based process draft","TEST · restricted Planar Milling pilot"};
            Put(pageSubtitle,"Text",en?eng[index]:tr[index]);
        }
        private object Metric(object p,int x,int w,string label,string value,string detail,int accent,int icon)
        {
            object c=Control(p,"Panel","",x,10,w,116);Palette(c,Line,Ink);object body=Control(c,"Panel","",1,1,w-2,114);Palette(body,Surface,Ink);Anchor(body,"Top, Bottom, Left, Right");
            object name=Label(body,label,14,12,w-49,20);Color(name,"ForeColor",Muted);Put(name,"Font",smallFont);Anchor(name,"Top, Left, Right");object pic=Picture(body,iconImages==null?null:iconImages[icon],w-38,10,24,24);Anchor(pic,"Top, Right");
            object num=Label(body,value,13,36,w-28,43);Put(num,"Font",metricFont);Color(num,"ForeColor",accent);Anchor(num,"Top, Left, Right");
            object desc=Label(body,detail,14,88,w-28,19);Put(desc,"Font",smallFont);Color(desc,"ForeColor",Muted);Anchor(desc,"Top, Left, Right");return c;
        }
        private void ResizeDetails(object page,object table,object detail,int top)
        {
            Event(page,"Resize",delegate{FitDetails(page,table,detail,top);});FitDetails(page,table,detail,top);
        }
        private static void FitDetails(object page,object table,object detail,int top)
        {
            int w=Math.Max(820,(int)Get(page,"Width")-24);
            int h=(int)Get(page,"Height");int th=Math.Max(175,(int)((h-top-24)*0.63));
            Bounds(table,12,top,w,th);Bounds(detail,12,top+th+12,w,Math.Max(110,h-top-th-24));
        }
        private string TextOf(object o){return (string)Get(o,"Text");}
        private static string Shown(Row r,string k){string v=r.Get(k);return v==""?"—":v;}
        // Native ListView table, through the same reflection bridge verified in v0.8.
        private object Table(object parent,int x,int y,int w,int h,string[] headers,int[] widths)
        {
            object v=Control(parent,"ListView","",x,y,w,h);EnumSet(v,"View","Details");
            Put(v,"FullRowSelect",true);Put(v,"GridLines",false);EnumSet(v,"BorderStyle","FixedSingle");Put(v,"MultiSelect",false);Put(v,"HideSelection",false);
            EnumSet(v,"HeaderStyle","Nonclickable");object cols=Get(v,"Columns");
            for(int i=0;i<headers.Length;i++){object c=New("ColumnHeader");Put(c,"Text",headers[i]);Put(c,"Width",widths[i]);Add(cols,c);}
            EnableTableTheme(v);return v;
        }
        private void TableRow(object table,string[] values)
        {
            object item=New("ListViewItem");Put(item,"Text",values[0]);object sub=Get(item,"SubItems");
            MethodInfo add=sub.GetType().GetMethod("Add",new Type[]{typeof(string)});
            for(int i=1;i<values.Length;i++)add.Invoke(sub,new object[]{values[i]});
            object items=Get(table,"Items");Palette(item,((int)Get(items,"Count")%2==0)?Surface:0x1D2833,Ink);Add(items,item);
        }
        private static int SelectedIndex(object table)
        {
            object indices=Get(table,"SelectedIndices");if((int)Get(indices,"Count")==0)return -1;
            return (int)indices.GetType().GetProperty("Item",new Type[]{typeof(int)}).GetValue(indices,new object[]{0});
        }
        private static string Short(Row r,string key){double? v=Number(r,key);return v.HasValue?v.Value.ToString(key=="TimeRaw"?"0.00":"0.####",Inv):Shown(r,key);}
        private static string Header(string key,bool en){int i=Array.IndexOf(Keys,key);return i<0?key:(en?Keys[i]:TR[i]);}
        private string[] Headers(string[] keys){string[] h=new string[keys.Length];for(int i=0;i<keys.Length;i++)h[i]=Header(keys[i],en);return h;}
        private static readonly string[] OpColumns={"Operation","Type","ToolNo","RPM","CutFeed","FeedUnit","Status","TimeRaw"};
        private static bool ValidPositive(double? d){return d.HasValue&&d.Value>0;}
        private static bool Diff(double? raw,double value,double absolute){return raw.HasValue&&Math.Abs(raw.Value-value)>Math.Max(absolute,Math.Abs(value)*0.005);}
        private string Review(Row r)
        {
            List<string> flags=new List<string>();
            if(r.ToolId<=0)flags.Add(T("Takım bilinmiyor","Tool unresolved"));
            if(r.Get("Status")!="Complete")flags.Add(T("Durumu incele","Review status")+": "+Shown(r,"Status"));
            if(r.Get("PathExists")!="True")flags.Add(T("Takım yolunu incele","Review toolpath"));
            if(r.Notes.Count>0)flags.Add(T("Okuma notu","Read notes"));
            if(r.Get("ToolType").IndexOf("DrillTap",StringComparison.OrdinalIgnoreCase)>=0)flags.Add(T("Kılavuz: adım/senkron kontrolü","Tap: pitch/synchronism review"));
            double? d=Number(r,"Diameter"),n=Number(r,"RPM"),f=Number(r,"CutFeed"),z=Number(r,"Flutes");
            bool mill=r.Get("ToolType")=="Mill / Mill5",drill=r.Get("ToolType").StartsWith("Drill / ",StringComparison.Ordinal);
            if(units=="Millimeters"&&(mill||drill)&&r.Get("FeedUnit")=="PerMinute"&&ValidPositive(d)&&ValidPositive(n)&&ValidPositive(f)){
                double vc=Math.PI*d.Value*n.Value/1000,fn=f.Value/n.Value;
                if(Diff(Number(r,"SurfaceSpeedRaw"),vc,0.01))flags.Add(T("Vc referans farkı","Vc reference difference"));
                if(mill&&ValidPositive(z)&&z.Value==Math.Floor(z.Value)&&Diff(Number(r,"FeedPerToothRaw"),fn/z.Value,0.00001))flags.Add(T("Fz referans farkı","Fz reference difference"));
            }
            return string.Join(" | ",flags.ToArray());
        }
        private string Nominal(Row r){
            double? d=Number(r,"Diameter"),n=Number(r,"RPM"),f=Number(r,"CutFeed"),z=Number(r,"Flutes");
            bool mill=r.Get("ToolType")=="Mill / Mill5",drill=r.Get("ToolType").StartsWith("Drill / ",StringComparison.Ordinal);
            if(units!="Millimeters"||!(mill||drill)||r.Get("FeedUnit")!="PerMinute"||!ValidPositive(d)||!ValidPositive(n)||!ValidPositive(f))return T("Nominal kontrol: uygulanamaz veya belirsiz","Nominal check: not applicable or unknown");
            double fn=f.Value/n.Value;string v="Vc = "+F(Math.PI*d.Value*n.Value/1000)+" m/min | fn = "+F(fn)+" mm/rev";
            if(mill&&ValidPositive(z)&&z.Value==Math.Floor(z.Value))v+=" | fz = "+F(fn/z.Value)+" mm/tooth";return v;
        }
        private void FillOps()
        {
            string q=TextOf(search).Trim();int mode=(int)Get(filterMode,"SelectedIndex");visible.Clear();object items=Get(opsList,"Items");Call0(items,"Clear");
            Call0(opsList,"BeginUpdate");try{
                foreach(Row r in rows){string hay=r.Get("Operation")+" "+r.Get("Tool")+" "+r.Get("Type")+" "+r.Get("Program")+" "+r.Get("Status");if(q.Length>0&&hay.IndexOf(q,StringComparison.OrdinalIgnoreCase)<0)continue;if(mode==1&&Review(r)=="")continue;if(mode==2&&r.Get("Status")=="Complete")continue;visible.Add(r);string[] vals=new string[OpColumns.Length];for(int i=0;i<vals.Length;i++)vals[i]=(i==3||i==4||i==7)?Short(r,OpColumns[i]):Shown(r,OpColumns[i]);TableRow(opsList,vals);}
            }finally{Call0(opsList,"EndUpdate");}
            Put(status,"Text",visible.Count+" / "+rows.Count);Put(opsDetail,"Text",T("Bir operasyon seçin.","Select an operation."));ClearPreview();
        }
        private void OpSelected(){int i=SelectedIndex(opsList);if(i<0||i>=visible.Count){Put(opsDetail,"Text","");return;}Row r=visible[i];StringBuilder s=new StringBuilder();s.AppendLine(Nominal(r)).AppendLine(T("İnceleme: ","Review: ")+Review(r)).AppendLine();for(int k=0;k<Keys.Length;k++)s.AppendLine((en?Keys[k]:TR[k])+": "+Shown(r,Keys[k]));Put(opsDetail,"Text",s.ToString());}
        private List<Row> ToolUsage(Row t){List<Row> used=new List<Row>();foreach(Row r in rows)if(r.ToolId==t.ToolId)used.Add(r);return used;}
        private string ToolReview(Row t)
        {
            List<string> flags=new List<string>();double? no=Number(t,"ToolNo");
            if(!no.HasValue||no.Value<=0)flags.Add(T("Numara eksik/belirsiz","Number missing/unclear"));
            else {foreach(Row u in unique)if(u.ToolId!=t.ToolId&&Number(u,"ToolNo")==no){flags.Add(T("Numara ortak (kanal/magazin kontrolü)","Shared number (check channel/magazine)"));break;}}
            string type=t.Get("ToolType");bool rotating=type.StartsWith("Mill /",StringComparison.Ordinal)||type.StartsWith("Drill /",StringComparison.Ordinal);
            if(rotating&&!ValidPositive(Number(t,"Diameter")))flags.Add(T("Çap eksik/pozitif değil","Diameter missing/nonpositive"));
            if(type.Contains("DrillTap")&&!ValidPositive(Number(t,"Pitch")))flags.Add(T("Kılavuz adımı doğrulanmalı","Verify tap pitch"));
            if(t.Notes.Count>0||t.Get("ExtraNotes")!="")flags.Add(T("Okuma notu var","Read notes"));
            return string.Join("; ",flags.ToArray());
        }
        private void FillTools()
        {
            visibleTools.Clear();Call0(Get(toolsList,"Items"),"Clear");string term=TextOf(toolSearch).Trim();int mode=(int)Get(toolFilter,"SelectedIndex");
            foreach(Row t in unique){List<Row> used=ToolUsage(t);string review=ToolReview(t);if(mode==1&&used.Count==0||mode==2&&used.Count!=0||mode==3&&review=="")continue;
                bool match=term=="";foreach(var kv in t.V)if(kv.Value.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0){match=true;break;}if(!match)continue;
                visibleTools.Add(t);TableRow(toolsList,new string[]{Shown(t,"Tool"),Shown(t,"ToolNo"),Shown(t,"ToolType"),Short(t,"Diameter"),used.Count.ToString(Inv),Shown(t,"Channel"),Total(used,"TimeRaw"),review});}
            Put(toolCount,"Text",visibleTools.Count+" / "+unique.Count);Put(toolsDetail,"Text",inventoryStatus+Environment.NewLine+T("Bir takım seçin. Boş alan = desteklenmiyor veya okunamadı. Kontrol işaretleri üretim onayı değildir.","Select a tool. Blank = unsupported or unavailable. Review flags are not production approval."));
        }
        private void ToolSelected(){int i=SelectedIndex(toolsList);if(i<0||i>=visibleTools.Count)return;Row t=visibleTools[i];StringBuilder s=new StringBuilder();foreach(string k in new string[]{"Tool","ToolNo","ToolType","Diameter","FluteLength","ToolHeight","CornerRadius","Flutes","NoseRadius","HolderLength"})s.AppendLine(Header(k,en)+": "+Shown(t,k));for(int j=0;j<ExtraToolKeys.Length;j++)if(t.Get(ExtraToolKeys[j])!="")s.AppendLine((en?ExtraToolKeys[j]:ExtraToolTR[j])+": "+Shown(t,ExtraToolKeys[j]));foreach(string n in t.Notes)s.AppendLine(n);List<Row> used=ToolUsage(t);s.AppendLine().AppendLine(T("Operasyonlar: ","Operations: ")+used.Count).AppendLine(T("Ham süre: ","Raw time: ")+Total(used,"TimeRaw")).AppendLine(T("İnceleme: ","Review: ")+ToolReview(t));foreach(Row r in used)s.AppendLine(Shown(r,"Operation"));Put(toolsDetail,"Text",s.ToString());}
        private static string Csv(string s){s=s??"";if(s.TrimStart().Length>0&&"=+-@".IndexOf(s.TrimStart()[0])>=0){double n;if(!double.TryParse(s,NumberStyles.Float,Inv,out n))s="'"+s;}return "\""+s.Replace("\"","\"\"")+"\"";}
        private void ExportTools(){try{
            string path=System.IO.Path.Combine(PathForReport(),"TibetNX_Tools_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+"_"+Guid.NewGuid().ToString("N").Substring(0,8)+".csv");
            List<string> keys=new List<string>(new string[]{"Tool","ToolNo","ToolType","Diameter","FluteLength","ToolHeight","CornerRadius","Flutes","NoseRadius","HolderLength"});keys.AddRange(ExtraToolKeys);
            StringBuilder csv=new StringBuilder();foreach(string k in keys)csv.Append(Csv(k)).Append(';');csv.AppendLine("OperationCount;RawTimeWithCoverage;PartUnits;Review;ReadNotes");
            foreach(Row t in visibleTools){foreach(string k in keys)csv.Append(Csv(t.Get(k))).Append(';');List<Row> used=ToolUsage(t);csv.Append(used.Count).Append(';').Append(Csv(Total(used,"TimeRaw"))).Append(';').Append(Csv(units)).Append(';').Append(Csv(ToolReview(t))).Append(';').AppendLine(Csv(string.Join(" | ",t.Notes.ToArray())));}
            File.WriteAllText(path,csv.ToString(),new UTF8Encoding(true));Put(toolsDetail,"Text",T("Filtrelenmiş takım CSV dosyası (yerel, CAM verisi içerir): ","Filtered tool CSV (local, contains CAM data): ")+Environment.NewLine+path);Session.GetSession().ListingWindow.WriteLine("Tool CSV: "+path);
        }catch(Exception ex){Put(toolsDetail,"Text",Error(ex));}}
        private void ClearPreview(){if(previewTable!=null)Call0(Get(previewTable,"Items"),"Clear");if(previewStatus!=null)Put(previewStatus,"Text",T("Önizleme güncel değil.","Preview not current."));}
        private string PreviewReason(Row r){
            if(units!="Millimeters")return T("Metrik parça gerekli","Metric part required");
            string t=r.Get("Type");if((t!="Adaptive Milling"&&t!="Planar Milling"&&t!="Planar Roughing"&&t!="Z-Level Milling")||r.Get("ToolType")!="Mill / Mill5")return T("Özel veya doğrulanmamış operasyon/takım","Special or unverified operation/tool");
            if(r.Get("Status")!="Complete"||r.Get("PathExists")!="True"||r.Notes.Count>0)return T("Durum veya okuma notu","Status or read notes");
            if(r.Get("FeedUnit")!="PerMinute"||r.Get("FeedInherited")!="False"||r.Get("FeedExpression").Trim()!="")return T("Birim, kalıtım veya ifade","Unit, inheritance or expression");
            if(!ValidPositive(Number(r,"CutFeed")))return T("Geçersiz ilerleme","Invalid feed");return "";
        }
        private void Preview(){ClearPreview();double pct;string text=TextOf(previewInput).Trim().Replace(',','.');if(!double.TryParse(text,NumberStyles.Float,Inv,out pct)||double.IsNaN(pct)||double.IsInfinity(pct)||pct< -90||pct>100){Put(previewStatus,"Text",T("-90 ile 100 arası girin.","Enter -90 to 100."));return;}int count=0;foreach(Row r in visible){string reason=PreviewReason(r);string next="—";if(reason==""){double v=Number(r,"CutFeed").Value*(1+pct/100);if(v>0&&!double.IsInfinity(v)&&!double.IsNaN(v)){next=F(v);count++;reason=T("Sadece önizleme","Preview only");}else reason=T("Geçersiz sonuç","Invalid result");}TableRow(previewTable,new string[]{Shown(r,"Operation"),Short(r,"CutFeed"),next,Shown(r,"FeedUnit"),reason});}Put(previewStatus,"Text",count+" / "+visible.Count+T(" hesaplandı"," calculated"));}
        // Only the previously tested PlanarMillingBuilder write path is permitted.
        private string PilotReason(Row r)
        {
            List<string> reasons=new List<string>();
            if(units!="Millimeters")reasons.Add(T("Metrik parça gerekli","Metric part required"));
            if(r.Get("Type")!="Planar Milling")reasons.Add(T("Tip kapsam dışı: ","Unsupported type: ")+Shown(r,"Type"));
            if(r.Get("ToolType")!="Mill / Mill5")reasons.Add(T("Takım kapsam dışı: ","Unsupported tool: ")+Shown(r,"ToolType"));
            if(r.Get("Builder")!="PlanarMillingBuilder")reasons.Add(T("Builder kapsam dışı: ","Unsupported builder: ")+Shown(r,"Builder"));
            if(r.Get("Status")!="Complete")reasons.Add(T("Durum Complete değil (NX içinde yeniden üret / doğrula): ","Status not Complete: ")+Shown(r,"Status"));
            if(r.Get("PathExists")!="True")reasons.Add(T("Takım yolu yok/belirsiz","Path absent/unknown"));
            if(r.Notes.Count>0)reasons.Add(T("Okuma notu: ","Read notes: ")+string.Join(" | ",r.Notes.ToArray()));
            if(r.Get("FeedUnit")!="PerMinute")reasons.Add(T("İlerleme birimi: ","Feed unit: ")+Shown(r,"FeedUnit"));
            if(r.Get("FeedInherited")!="False")reasons.Add(T("Kalıtım: ","Inheritance: ")+Shown(r,"FeedInherited"));
            if(r.Get("FeedExpression").Trim()!="")reasons.Add(T("İfadeli ilerleme","Expression-based feed"));
            if(!ValidPositive(Number(r,"CutFeed")))reasons.Add(T("Geçersiz ilerleme","Invalid feed"));
            if(r.Get("SpindleModeRaw")!="0")reasons.Add(T("Spindle modu kapsam dışı: ","Unsupported spindle mode: ")+Shown(r,"SpindleModeRaw"));
            if(!ValidPositive(Number(r,"RPM")))reasons.Add(T("Geçersiz RPM","Invalid RPM"));
            return string.Join("; ",reasons.ToArray());
        }
        private bool PilotEligible(Row r){return PilotReason(r)=="";}
        private string EditSelectionSummary()
        {
            int eligible=0;foreach(Row r in editable)if(PilotEligible(r))eligible++;
            StringBuilder s=new StringBuilder();s.AppendLine(eligible+" / "+editable.Count+T(" ön aday. Uygulamada canlı NX kontrolü ayrıca yapılır."," preliminary candidates. Live NX checks also run before apply."));
            object indices=Get(editList,"SelectedIndices");int count=(int)Get(indices,"Count");
            if(count==0){s.AppendLine(T("Bir satır seçerek uygunluk nedenlerini görün. Ctrl/Shift ile çoklu seçim.","Select a row to see eligibility reasons. Ctrl/Shift for multiple selection."));return s.ToString();}
            PropertyInfo item=indices.GetType().GetProperty("Item",new Type[]{typeof(int)});
            for(int i=0;i<count;i++){Row r=editable[(int)item.GetValue(indices,new object[]{i})];string reason=PilotReason(r);s.AppendLine(Shown(r,"Operation")+" | "+(reason==""?T("Ön aday","Preliminary candidate"):reason));}
            return s.ToString();
        }
        private sealed class EditPlan
        {
            public Row Before;
            public double Next;
            public CAM.Operation Target;
        }
        private List<EditPlan> prepared;
        private bool editBlocked, rollbackUncertain;
        private object editMode;
        private static readonly string[] GuardKeys={"Operation","Program","Geometry","Method","Tool","ToolNo","ToolType","Type","Builder","Diameter","Flutes","RPM","FeedUnit","FeedInherited","SpindleModeRaw","PartStock","WallStock","FloorStock","FloorSameAsPart","Tolerance0","Tolerance1"};
        private static bool SameNumber(double a,double b){return Math.Abs(a-b)<=Math.Max(1e-8,Math.Abs(b)*1e-10);}
        private static void CheckFields(Row expected,Row actual,string[] keys)
        {
            if(actual.Notes.Count>0)throw new InvalidOperationException("Read notes: "+actual.Get("Operation"));
            foreach(string key in keys)if(expected.Get(key)!=actual.Get(key))throw new InvalidOperationException(actual.Get("Operation")+": changed field "+key);
        }
        private static void CheckBefore(Row expected,Row actual)
        {
            CheckFields(expected,actual,GuardKeys);
            CheckFields(expected,actual,new string[]{"CutFeed","FeedExpression","Status","PathExists"});
        }
        private List<EditPlan> BuildPlan()
        {
            object indices=Get(editList,"SelectedIndices");int count=(int)Get(indices,"Count");
            if(count<1||count>20)throw new ArgumentException(T("1–20 operasyon seçin.","Select 1–20 operations."));
            bool percent=(int)Get(editMode,"SelectedIndex")==0;
            if(!percent&&count!=1)throw new ArgumentException(T("Mutlak F için tek operasyon seçin.","Select one operation for absolute F."));
            double value;string text=TextOf(editValue).Trim().Replace(',','.');
            if(!double.TryParse(text,NumberStyles.Float,Inv,out value)||double.IsNaN(value)||double.IsInfinity(value))throw new ArgumentException(T("Geçerli sayı girin.","Enter a valid number."));
            if(percent&&(value==0||value< -10||value>10))throw new ArgumentException(T("Yüzde sıfırdan farklı ve -10 ile +10 arasında olmalı.","Percentage must be nonzero and between -10 and +10."));
            List<EditPlan> plans=new List<EditPlan>();
            PropertyInfo item=indices.GetType().GetProperty("Item",new Type[]{typeof(int)});
            for(int i=0;i<count;i++){
                int index=(int)item.GetValue(indices,new object[]{i});Row r=editable[index];
                if(!PilotEligible(r))throw new InvalidOperationException(r.Get("Operation")+": "+PilotReason(r));
                double old=Number(r,"CutFeed").Value,next=percent?old*(1+value/100):value;
                if(double.IsNaN(next)||double.IsInfinity(next)||next<=0||SameNumber(next,old)||next<old*0.9-1e-8||next>old*1.1+1e-8)throw new ArgumentException("Invalid or out-of-range feed: "+r.Get("Operation"));
                plans.Add(new EditPlan{Before=r,Next=next});
            }
            return plans;
        }
        private void InvalidateEdit(){prepared=null;if(editConsent!=null)Put(editConsent,"Text","");}
        private void EditPreview()
        {
            InvalidateEdit();
            try{
                List<EditPlan> plan=BuildPlan();StringBuilder s=new StringBuilder();
                s.AppendLine(plan.Count+T(" seçili operasyon | F (mm/dk)"," selected operations | F (mm/min)"));
                foreach(EditPlan e in plan)s.AppendLine(e.Before.Get("Operation")+" | "+e.Before.Get("CutFeed")+" → "+e.Next.ToString("G15",Inv));
                s.AppendLine(T("Ayrı test kopyası ve sabit 3 eksenli işlemler olduğunu onaylıyorsan TEST yaz. Takım yolu üretme, post ve kaydetme yapılmaz.","Type TEST only if this is a separate test copy and all operations are fixed 3-axis. No generation, posting or saving."));
                Put(editInfo,"Text",s.ToString());prepared=plan;
            }catch(Exception ex){Put(editInfo,"Text",Error(ex));}
        }
        private void RequestReload(string notice){if(rollbackUncertain){Put(editInfo,"Text",T("Geri alma doğrulanamadı. Test kopyasını kaydetmeden kapatın.","Undo uncertain. Close test copy without saving."));return;}ReloadRequested=true;ReloadNotice=notice;Call0(form,"Close");}
        private void ApplyPilot()
        {
            List<EditPlan> plan;
            try{plan=BuildPlan();}catch(Exception ex){Put(editInfo,"Text",Error(ex));return;}
            if(editBlocked||prepared==null||prepared.Count!=plan.Count||TextOf(editConsent).Trim()!="TEST"){
                Put(editInfo,"Text",T("Önce önizleme yapın, ardından TEST yazın.","Preview first, then type TEST."));return;}
            for(int i=0;i<plan.Count;i++)if(plan[i].Before!=prepared[i].Before||!SameNumber(plan[i].Next,prepared[i].Next)){InvalidateEdit();Put(editInfo,"Text",T("Seçim değişti. Yeniden önizleyin.","Selection changed. Preview again."));return;}
            Session ses=Session.GetSession();Session.UndoMarkId mark=default(Session.UndoMarkId);bool marked=false;
            CAM.OperationBuilder b=null;CAM.CAMSetup setup=null;string markName="Tibet NX - batch test cut feed";
            try{
                Part p=ses.Parts.Work;
                if(p==null||!p.Tag.Equals(originalPart)||p.PartUnits.ToString()!="Millimeters"||p.IsReadOnly||!p.HasWriteAccess)throw new InvalidOperationException("Work part changed or not writable.");
                setup=p.CAMSetup;if(setup==null)throw new InvalidOperationException("No CAM setup.");
                // Preflight every target before creating any edit builder or committing any changes.
                foreach(EditPlan e in plan){
                    foreach(CAM.Operation op in setup.CAMOperationCollection)if(op.Tag.Equals(e.Before.OpTag)){e.Target=op;break;}
                    if(e.Target==null||e.Target.HasOtherInstances||e.Target.IsDivided||e.Target.IsMirror())throw new InvalidOperationException("Missing, shared, divided or mirrored operation: "+e.Before.Get("Operation"));
                    Row fresh=ReadOp(e.Target,setup,new Dictionary<Tag,Row>());
                    if(!PilotEligible(fresh))throw new InvalidOperationException("Operation no longer eligible: "+e.Before.Get("Operation"));
                    CheckBefore(e.Before,fresh);
                }
                mark=ses.SetUndoMark(Session.MarkVisibility.Visible,markName);marked=true;
                foreach(EditPlan e in plan){
                    Row fresh=ReadOp(e.Target,setup,new Dictionary<Tag,Row>());CheckBefore(e.Before,fresh);
                    if(!PilotEligible(fresh)||e.Target.HasOtherInstances||e.Target.IsDivided||e.Target.IsMirror())throw new InvalidOperationException("Operation changed during batch.");
                    b=setup.CAMOperationCollection.CreateBuilder(e.Target);
                    CAM.PlanarMillingBuilder planar=b as CAM.PlanarMillingBuilder;if(planar==null)throw new InvalidOperationException("Unexpected builder.");
                    CAM.InheritableFeedBuilder f=planar.FeedsBuilder.FeedCutBuilder;
                    if(f==null||f.Unit.ToString()!="PerMinute"||f.InheritanceStatus||!string.IsNullOrWhiteSpace(f.ExpressionString)||!SameNumber(f.Value,Number(e.Before,"CutFeed").Value))throw new InvalidOperationException("Feed is not the expected local numeric per-minute value.");
                    f.Value=e.Next;if(!b.Validate())throw new InvalidOperationException("NX builder validation failed.");
                    b.Commit();b.Destroy();b=null;
                }
                // Verify the complete batch after all commits, not only each individual operation.
                StringBuilder result=new StringBuilder();result.AppendLine("TEST BATCH: "+plan.Count+" operations.");
                foreach(EditPlan e in plan){
                    Row after=ReadOp(e.Target,setup,new Dictionary<Tag,Row>());CheckFields(e.Before,after,GuardKeys);
                    if(!Number(after,"CutFeed").HasValue||!SameNumber(Number(after,"CutFeed").Value,e.Next)||after.Get("FeedExpression").Trim()!="")throw new InvalidOperationException("Readback mismatch: "+e.Before.Get("Operation"));
                    result.AppendLine(e.Before.Get("Operation")+" | F "+e.Before.Get("CutFeed")+" -> "+after.Get("CutFeed")+" mm/min | status: "+after.Get("Status"));
                }
                result.AppendLine("One NX Undo mark. Regenerate and verify separately. Not release approved.");
                string msg=result.ToString();ses.ListingWindow.WriteLine(msg);RequestReload(msg);
            }catch(Exception ex){
                if(b!=null){try{b.Destroy();}catch(Exception){}b=null;}
                string result="";
                if(marked){try{
                    ses.UndoToMark(mark,markName);
                    foreach(EditPlan e in plan){CAM.Operation restored=null;foreach(CAM.Operation op in setup.CAMOperationCollection)if(op.Tag.Equals(e.Before.OpTag)){restored=op;break;}
                        if(restored==null)throw new InvalidOperationException("Rollback target missing.");CheckBefore(e.Before,ReadOp(restored,setup,new Dictionary<Tag,Row>()));}
                    ses.DeleteUndoMark(mark,markName);result=" | Undo returned and selected fields matched original snapshot.";
                }catch(Exception undo){rollbackUncertain=true;result=" | UNDO NOT VERIFIED: "+Error(undo)+". Do not save; discard test copy.";}}
                string msg="TEST BATCH FAILED: "+Error(ex)+result;ses.ListingWindow.WriteLine(msg);Put(editInfo,"Text",msg);editBlocked=true;Put(editApply,"Enabled",false);InvalidateEdit();
            }
        }
        private void BuildEditPage(object host)
        {
            object p=Page(host,T("Toplu düzenleme","Batch edit"));editable.Clear();prepared=null;
            Label(p,T("TEST • Sabit 3 eksen Planar Milling / Mill5 • Ctrl/Shift ile 1–20 operasyon seç.","TEST • Fixed 3-axis Planar Milling / Mill5 • Ctrl/Shift to select 1–20 operations."),12,10,815,30);
            Label(p,T("Tüm operasyonlar listelenir. Sadece ön adaylar test edilebilir. Satır seçerek nedenleri görün.","All operations listed. Only preliminary candidates may be tested. Select a row for reasons."),12,42,815,44);
            editList=Table(p,12,90,815,170,new string[]{T("Operasyon","Operation"),"RPM","F (mm/min)",T("NX durumu","NX status"),T("Düzenleme / neden","Edit / reason")},new int[]{230,80,90,100,300});Put(editList,"MultiSelect",true);Anchor(editList,"Top, Left, Right");
            foreach(Row r in rows){editable.Add(r);string reason=PilotReason(r);TableRow(editList,new string[]{Shown(r,"Operation"),Short(r,"RPM"),Short(r,"CutFeed"),Shown(r,"Status"),reason==""?T("Ön aday","Preliminary candidate"):reason});}
            Label(p,T("Düzenleme modu","Edit mode"),12,270,190,24);editMode=Control(p,"ComboBox","",12,295,205,26);EnumSet(editMode,"DropDownStyle","DropDownList");Add(Get(editMode,"Items"),T("Yüzde (±%10)","Percent (+/-10%)"));Add(Get(editMode,"Items"),T("Mutlak F (tek operasyon)","Absolute F (single operation)"));Put(editMode,"SelectedIndex",0);
            Label(p,T("Değer","Value"),229,270,105,24);editValue=Box(p,"0",229,295,105,28,false,false);
            Button(p,T("Önizleme","Preview"),347,290,126,delegate{EditPreview();});Label(p,T("Onay: TEST","Confirm: TEST"),486,270,125,24);editConsent=Box(p,"",486,295,100,28,false,false);
            editApply=Button(p,T("Test uygula","Apply test"),600,290,155,delegate{ApplyPilot();});StyleButton(editApply,0x79512C,0xFFF3DF,false);if(editBlocked)Put(editApply,"Enabled",false);
            editInfo=Box(p,EditSelectionSummary(),12,345,815,175,true,true);Anchor(editInfo,"Top, Bottom, Left, Right");
            Event(editList,"SelectedIndexChanged",delegate{InvalidateEdit();Put(editInfo,"Text",EditSelectionSummary());});
            Event(editValue,"TextChanged",delegate{InvalidateEdit();Put(editInfo,"Text",T("Değer değişti; önizleme gerekli.","Value changed; preview required."));});Event(editMode,"SelectedIndexChanged",delegate{InvalidateEdit();Put(editInfo,"Text",T("Mod değişti; önizleme gerekli.","Mode changed; preview required."));});
        }
        private static void Anchor(object control,string flags){EnumSet(control,"Anchor",flags);}
        private static double Positive(object b){string s=(string)Get(b,"Text");double v;if(!double.TryParse(s,NumberStyles.Float,CultureInfo.CurrentCulture,out v)&&!double.TryParse(s,NumberStyles.Float,Inv,out v)&&!double.TryParse(s.Replace(',','.'),NumberStyles.Float,Inv,out v))throw new ArgumentException("Invalid numeric value");if(double.IsNaN(v)||double.IsInfinity(v)||v<=0)throw new ArgumentException("Positive finite value required");return v;}
        private static string F(double v){if(double.IsNaN(v)||double.IsInfinity(v))throw new ArgumentException("Result out of range");return v.ToString("0.######",Inv);}
        private void Calculator(object p,int top,string title,string[] labels,string[] defaults,Func<double[],string> compute)
        {
            Label(p,title,12,top,820,23);object[] inputs=new object[labels.Length];for(int i=0;i<labels.Length;i++){Label(p,labels[i],12+i*175,top+26,168,25);inputs[i]=Box(p,defaults[i],12+i*175,top+51,155,26,false,false);}object result=Box(p,"",12,top+86,820,36,false,true);Button(p,T("Hesapla","Calculate"),715,top+48,115,delegate{try{double[] v=new double[inputs.Length];for(int i=0;i<v.Length;i++)v[i]=Positive(inputs[i]);Put(result,"Text",compute(v));}catch(Exception e){Put(result,"Text",T("Geçersiz giriş: ","Invalid input: ")+Error(e));}});foreach(object input in inputs)Event(input,"TextChanged",delegate{Put(result,"Text","");});
        }
        // Integrated tools. No NX mutation in any of these pages.
        private object Choice(object p,int x,int y,int w,string[] values){object c=Control(p,"ComboBox","",x,y,w,27);EnumSet(c,"DropDownStyle","DropDownList");foreach(string v in values)Add(Get(c,"Items"),v);Put(c,"SelectedIndex",0);return c;}
        private string PickFile(string filter){object dlg=New("OpenFileDialog");try{Put(dlg,"Filter",filter);Put(dlg,"CheckFileExists",true);object result=dlg.GetType().GetMethod("ShowDialog",Type.EmptyTypes).Invoke(dlg,null);return result.ToString()=="OK"?(string)Get(dlg,"FileName"):null;}finally{((IDisposable)dlg).Dispose();}}
        private static string LocalFile(string prefix,string ext){Directory.CreateDirectory(PathForReport());return System.IO.Path.Combine(PathForReport(),prefix+"_"+DateTime.Now.ToString("yyyyMMdd_HHmmss",Inv)+"_"+Guid.NewGuid().ToString("N").Substring(0,8)+ext);}
        private static void LimitedFile(string path,long limit){if(new FileInfo(path).Length>limit)throw new ArgumentException("File exceeds size limit: "+limit);}
        private static string Pack(string value){return Convert.ToBase64String(Encoding.UTF8.GetBytes(value??""));}
        private static string Unpack(string value){return Encoding.UTF8.GetString(Convert.FromBase64String(value));}
        private static string Key(Row r){return Pack(r.Get("Program"))+":"+Pack(r.Get("Operation"));}
        private static double Numeric(string s){double d;if(!double.TryParse(s.Trim().Replace(',','.'),NumberStyles.Float,Inv,out d)||double.IsNaN(d)||double.IsInfinity(d))throw new ArgumentException("Invalid numeric input");return d;}
        private void BuildProfiles(object host){
            object p=Page(host,T("Tezgâh / malzeme","Machine / material"));
            Label(p,T("Kullanıcı tanımlı limitler ve teknoloji kayıtları. Üretici verisi değildir; NX'e yazılmaz.","User-defined limits and technology records. Not manufacturer data; never written to NX."),12,8,820,44);
            Label(p,T("Tezgâh adı","Machine name"),12,55,200,25);object name=Box(p,"",12,80,240,28,false,false);
            Label(p,T("Tezgâh tipi","Machine type"),270,55,220,25);object type=Choice(p,270,80,240,new string[]{"3-axis mill","4-axis mill","5-axis mill","Turning","VTL","Mill-Turn"});
            Label(p,T("Kontrol ünitesi","Controller"),528,55,230,25);object control=Choice(p,528,80,275,new string[]{"Siemens Sinumerik","Fanuc","Heidenhain","Other"});
            Label(p,"Max RPM",12,120,240,25);object rpm=Box(p,"",12,145,240,28,false,false);Label(p,"Max F (mm/min)",270,120,240,25);object feed=Box(p,"",270,145,240,28,false,false);Label(p,"Max C (deg/min)",528,120,275,25);object c=Box(p,"",528,145,275,28,false,false);
            Label(p,T("Malzeme / kalite","Material / grade"),12,184,240,25);object mat=Box(p,"",12,210,240,28,false,false);Label(p,"Vc (m/min)",270,184,240,25);object vc=Box(p,"",270,210,240,28,false,false);Label(p,"fz (mm/tooth)",528,184,275,25);object fz=Box(p,"",528,210,275,28,false,false);
            object[] fields={name,type,control,rpm,feed,c,mat,vc,fz};object output=Box(p,"",12,312,820,208,true,true);Anchor(output,"Top, Bottom, Left, Right");
            Button(p,T("Profili kaydet","Save profile"),12,263,150,delegate{try{if(TextOf(name).Trim()=="")throw new ArgumentException("Machine name required");Positive(rpm);Positive(feed);if(TextOf(c).Trim()!="")Positive(c);if(TextOf(vc).Trim()!="")Positive(vc);if(TextOf(fz).Trim()!="")Positive(fz);string path=LocalFile("TibetNX_Profile",".tnprofile");List<string> lines=new List<string>();lines.Add("TIBETNX_PROFILE_1");foreach(object f in fields)lines.Add(Pack(TextOf(f)));File.WriteAllLines(path,lines.ToArray());Put(output,"Text",path);}catch(Exception e){Put(output,"Text",Error(e));}});
            Button(p,T("Profil aç","Open profile"),172,263,145,delegate{try{string path=PickFile("Tibet NX profile (*.tnprofile)|*.tnprofile");if(path==null)return;LimitedFile(path,65536);string[] lines=File.ReadAllLines(path);if(lines.Length!=10||lines[0]!="TIBETNX_PROFILE_1")throw new ArgumentException("Invalid profile");string[] vals=new string[9];for(int i=0;i<9;i++)vals[i]=Unpack(lines[i+1]);for(int i=0;i<9;i++)Put(fields[i],"Text",vals[i]);Put(output,"Text",path);}catch(Exception e){Put(output,"Text",Error(e));}});
            Button(p,T("Limitleri incele","Review limits"),328,263,180,delegate{try{double nmax=Positive(rpm),fmax=Positive(feed);StringBuilder s=new StringBuilder();int checkedN=0,checkedF=0,flags=0;s.AppendLine(T("Sadece nominal program değerleri. CSS, çok kanallı tezgâh, ivme ve gerçek eksen hızı doğrulanmaz.","Nominal programmed values only; CSS, channels, acceleration and actual axis speeds not verified."));foreach(Row r in rows){double? n=Number(r,"RPM"),f=Number(r,"CutFeed");if(r.Get("SpindleModeRaw")=="0"&&ValidPositive(n)){checkedN++;if(n.Value>nmax){flags++;s.AppendLine(r.Get("Operation")+" | RPM "+F(n.Value)+" > "+F(nmax));}}if(units=="Millimeters"&&r.Get("FeedUnit")=="PerMinute"&&ValidPositive(f)){checkedF++;if(f.Value>fmax){flags++;s.AppendLine(r.Get("Operation")+" | F "+F(f.Value)+" > "+F(fmax));}}}s.AppendLine("RPM: "+checkedN+"/"+rows.Count+" | F: "+checkedF+"/"+rows.Count+" | Flags: "+flags);s.AppendLine(T("C limiti kayıt içindir; eksen yolu analizi yok.","C limit is recorded only; no axis-path analysis."));Put(output,"Text",s.ToString());}catch(Exception e){Put(output,"Text",Error(e));}});
        }
        private void BuildAdvancedCalc(object host){object p=Page(host,T("İleri hesaplar","Advanced calculations"));
            Calculator(p,10,T("Frezeleme: Vc ve fz'den nominal devir / ilerleme","Milling: nominal rpm / feed from Vc and fz"),new string[]{"D (mm)","Vc (m/min)","fz (mm/tooth)","z"},new string[]{"10","100","0.05","4"},delegate(double[] v){if(v[3]!=Math.Floor(v[3]))throw new ArgumentException("z integer required");double n=1000*v[1]/(Math.PI*v[0]);return "n = "+F(n)+" rpm | Vf = "+F(n*v[2]*v[3])+" mm/min";});
            Calculator(p,145,T("Talaş kaldırma ve güç – sabit kesit, teorik","MRR and power – constant engagement, theoretical"),new string[]{"ap (mm)","ae (mm)","Vf (mm/min)","kc (N/mm²)"},new string[]{"2","5","500","1800"},delegate(double[] v){double q=v[0]*v[1]*v[2];return "Q = "+F(q/1000)+" cm³/min | Pc = "+F(q*v[3]/60000000)+" kW";});
            Calculator(p,280,T("İç / dış dairesel interpolasyon – takım merkezi F","Internal / external circle – tool centre feed"),new string[]{"D contour (mm)","D tool (mm)","Vf contour (mm/min)"},new string[]{"100","10","500"},delegate(double[] v){if(v[1]>=v[0])throw new ArgumentException("Tool diameter must be smaller than contour for internal case");return "Internal = "+F(v[2]*(v[0]-v[1])/v[0])+" | External = "+F(v[2]*(v[0]+v[1])/v[0])+" mm/min";});
            Calculator(p,415,T("Maliyet – kullanıcı doğrulamalı süre, tahmini","Cost – user-verified duration, estimate"),new string[]{T("Süre (dk)","Time (min)"),T("Saatlik ücret","Hourly rate"),T("Adet","Quantity")},new string[]{"60","1000","1"},delegate(double[] v){if(v[2]!=Math.Floor(v[2]))throw new ArgumentException("Quantity must be integer");double cost=v[0]/60*v[1];return T("Parça başına: ","Per part: ")+F(cost)+" | "+T("Toplam: ","Total: ")+F(cost*v[2]);});
            Label(p,T("Hesaplar nominaldir. Kesici üreticisi, gerçek efektif çap, tezgâh ve post ayarları ile doğrulayın. Maliyet hesabına kurulum, takım ve diğer giderler dahil değildir.","Nominal calculations. Validate with tool supplier, effective diameter, machine and post settings. Cost excludes setup, tooling and other costs."),12,550,820,75);
        }
        private void BuildBatchReview(object host){object p=Page(host,T("Parametre planı","Parameter plan"));Label(p,T("Operasyonlar sayfasındaki güncel filtreyle plan oluşturur. Her değişiklikten sonra yeniden oluşturun; NX'e yazılmaz.","Builds from the current Operations filter. Rebuild after changes; never writes to NX."),12,10,820,48);
            string[] keys={"CutFeed","RPM","Tolerance0","Tolerance1","PartStock","WallStock","FloorStock"};object field=Choice(p,12,62,230,keys);object mode=Choice(p,254,62,170,new string[]{"%","Absolute"});object value=Box(p,"0",437,62,110,28,false,false);object list=Table(p,12,113,820,395,new string[]{T("Operasyon","Operation"),"Field","Old","New",T("Not","Note")},new int[]{230,110,85,85,300});Anchor(list,"Top, Bottom, Left, Right");
            Button(p,T("Plan oluştur","Build plan"),565,56,180,delegate{Call0(Get(list,"Items"),"Clear");try{double v=Numeric(TextOf(value));bool pct=(int)Get(mode,"SelectedIndex")==0;if(pct&&(v< -90||v>100))throw new ArgumentException("Percent -90..100");string k=keys[(int)Get(field,"SelectedIndex")];foreach(Row r in visible){double? old=Number(r,k);string next="—",reason="";if(units!="Millimeters"||!old.HasValue||r.Notes.Count>0)reason=T("Eksik / belirsiz veri","Missing / uncertain data");else if(PreviewReason(r)!="")reason=PreviewReason(r);else if(k=="RPM"&&r.Get("SpindleModeRaw")!="0")reason=T("Spindle modu belirsiz","Spindle mode uncertain");else{double a=pct?old.Value*(1+v/100):v;if(double.IsNaN(a)||double.IsInfinity(a)||(k.StartsWith("Tolerance",StringComparison.Ordinal)&&a<=0)||((k=="RPM"||k=="CutFeed")&&a<=0))reason=T("Geçersiz değer","Invalid value");else{next=F(a);reason=T("Sadece plan; kalıtım ve alan anlamı doğrulanmalı","Plan only; verify inheritance and field meaning");}}TableRow(list,new string[]{r.Get("Operation"),k,Short(r,k),next,reason});}}catch(Exception e){TableRow(list,new string[]{Error(e),"","","",""});}});
        }
        // A lexical NC review, not a control interpreter or safety checker.
        private static string StripNC(string line){StringBuilder s=new StringBuilder();int depth=0;foreach(char c in line){if(c=='('){depth++;continue;}if(c==')'){if(depth>0)depth--;continue;}if(depth>0)continue;if(c==';')break;s.Append(char.ToUpperInvariant(c));}return s.ToString();}
        private void BuildNC(object host){object p=Page(host,T("NC inceleme","NC review"));Label(p,T("Yerel dosya, salt okunur metin taraması. Siemens / Fanuc ISO sözcükleri; Heidenhain Klartext yorumlanmaz. Simülasyon veya NC doğrulama değildir.","Local read-only text scan. Siemens / Fanuc ISO words; no Heidenhain Klartext interpretation. Not simulation or NC verification."),12,10,820,64);object ctrl=Choice(p,12,84,230,new string[]{"Siemens ISO","Fanuc ISO","Heidenhain / other (text only)"});object result=Box(p,"",12,135,820,380,true,true);Anchor(result,"Top, Bottom, Left, Right");
            Button(p,T("NC dosyası aç","Open NC file"),260,78,185,delegate{try{string path=PickFile("NC / text|*.nc;*.mpf;*.spf;*.tap;*.txt;*.h;*.i|All files|*.*");if(path==null)return;LimitedFile(path,8*1024*1024);int lines=0,words=0,g93=0,g94=0,g95=0,macro=0;double maxS=0,maxF=0;bool iso=(int)Get(ctrl,"SelectedIndex")<2;foreach(string raw in File.ReadLines(path)){lines++;if(!iso)continue;string s=StripNC(raw);if(s.IndexOf('#')>=0||s.IndexOf('[')>=0||s.IndexOf('=')>=0)macro++;for(int i=0;i<s.Length;i++){char letter=s[i];if(letter!='G'&&letter!='S'&&letter!='F')continue;int j=i+1;while(j<s.Length&&char.IsWhiteSpace(s[j]))j++;int begin=j;if(j<s.Length&&(s[j]=='+'||s[j]=='-'))j++;while(j<s.Length&&((s[j]>='0'&&s[j]<='9')||s[j]=='.'))j++;double v;if(j==begin||!double.TryParse(s.Substring(begin,j-begin),NumberStyles.Float,Inv,out v)||double.IsNaN(v)||double.IsInfinity(v))continue;words++;if(letter=='S')maxS=Math.Max(maxS,v);if(letter=='F')maxF=Math.Max(maxF,v);if(letter=='G'){if(v==93)g93++;if(v==94)g94++;if(v==95)g95++;}i=j-1;}}Put(result,"Text",System.IO.Path.GetFileName(path)+Environment.NewLine+"Lines: "+lines+Environment.NewLine+(iso?"Literal words: "+words+"\r\nMax raw S: "+F(maxS)+"\r\nMax raw F: "+F(maxF)+"\r\nG93 / G94 / G95 literal counts: "+g93+" / "+g94+" / "+g95+"\r\nMacro-like lines: "+macro: "Text mode: no word analysis")+"\r\n"+T("Birim, modal durum, makro, kanal, hareket ve çarpışma doğrulanmadı. Ham S/F değerleri limit kontrolü değildir.","Units, modal state, macros, channels, motion and collisions are not verified. Raw S/F values are not a limit check."));}catch(Exception e){Put(result,"Text",Error(e));}});
        }
        private static readonly string[] CompareKeys={"Program","Operation","Type","Tool","ToolNo","Geometry","Method","RPM","CutFeed","FeedUnit","Tolerance0","Tolerance1","PartStock","WallStock","FloorStock","Status","PathExists","TimeRaw"};
        private void BuildDocs(object host){object p=Page(host,T("Setup / revizyon","Setup / revision"));Label(p,T("Yerel, yazdırılabilir setup sheet ve CAM anlık görüntü karşılaştırması. Üretim onayı değildir.","Local printable setup sheet and CAM snapshot comparison. Not production approval."),12,10,820,50);object result=Box(p,"",12,111,820,405,true,true);Anchor(result,"Top, Bottom, Left, Right");
            Button(p,T("Setup sheet","Setup sheet"),12,63,155,delegate{try{string path=LocalFile("TibetNX_Setup",".html");StringBuilder s=new StringBuilder("<!doctype html><html><head><meta charset='utf-8'><meta http-equiv='Content-Security-Policy' content=\"default-src 'none'; style-src 'unsafe-inline'\"><title>Tibet NX Setup</title><style>body{font:14px Arial;margin:24px;color:#17283c}table{border-collapse:collapse;width:100%;font-size:11px}td,th{border:1px solid #ccd6df;padding:5px;text-align:left}th{background:#e6eef5}h1{color:#176c9d}@media print{thead{display:table-header-group}tr{break-inside:avoid}}</style></head><body><h1>TIBET NX | Setup sheet</h1>");s.Append("<p>REVIEW ONLY | NX ").Append(H(release)).Append(" | ").Append(H(units)).Append(" | ").Append(H(DateTime.Now.ToString("s",Inv))).Append("</p><p>Raw time: ").Append(H(Total(rows,"TimeRaw"))).Append(". No verified setup order, machine, fixtures, offsets or release status.</p><h2>Operations (collection order, not verified NC order)</h2><table><thead><tr>");string[] ks={"Program","Operation","Tool","ToolNo","RPM","CutFeed","FeedUnit","Status","TimeRaw"};foreach(string k in ks)s.Append("<th>").Append(H(k)).Append("</th>");s.Append("</tr></thead><tbody>");foreach(Row r in rows){s.Append("<tr>");foreach(string k in ks)s.Append("<td>").Append(H(r.Get(k))).Append("</td>");s.Append("</tr>");}s.Append("</tbody></table><h2>Tools</h2><table><thead><tr>");ks=new string[]{"Tool","ToolNo","ToolType","Diameter","ToolHeight","FluteLength","Channel"};foreach(string k in ks)s.Append("<th>").Append(H(k)).Append("</th>");s.Append("</tr></thead><tbody>");foreach(Row r in unique){s.Append("<tr>");foreach(string k in ks)s.Append("<td>").Append(H(r.Get(k))).Append("</td>");s.Append("</tr>");}s.Append("</tbody></table></body></html>");File.WriteAllText(path,s.ToString(),Encoding.UTF8);Put(result,"Text",path+"\r\n"+T("Tarayıcıda açıp yazdır / PDF olarak kaydet.","Open in browser and print / save as PDF."));}catch(Exception e){Put(result,"Text",Error(e));}});
            Button(p,T("Revizyon kaydet","Save snapshot"),177,63,180,delegate{try{string path=LocalFile("TibetNX_Revision",".tnsnap");List<string> data=new List<string>();data.Add("TIBETNX_SNAPSHOT_1\t"+Pack(units));foreach(Row r in rows){List<string> a=new List<string>();foreach(string k in CompareKeys)a.Add(Pack(r.Get(k)));data.Add(string.Join("\t",a.ToArray()));}File.WriteAllLines(path,data.ToArray(),Encoding.UTF8);Put(result,"Text",path);}catch(Exception e){Put(result,"Text",Error(e));}});
            Button(p,T("Revizyon karşılaştır","Compare snapshot"),367,63,205,delegate{try{string path=PickFile("Tibet NX snapshot (*.tnsnap)|*.tnsnap");if(path==null)return;LimitedFile(path,16*1024*1024);string[] lines=File.ReadAllLines(path);if(lines.Length<1||lines[0]!="TIBETNX_SNAPSHOT_1\t"+Pack(units))throw new ArgumentException("Snapshot format / part units mismatch");Dictionary<string,Row> before=new Dictionary<string,Row>(),after=new Dictionary<string,Row>();for(int i=1;i<lines.Length;i++){string[] cells=lines[i].Split('\t');if(cells.Length!=CompareKeys.Length)throw new ArgumentException("Snapshot field count");Row r=new Row();for(int j=0;j<cells.Length;j++)r.Set(CompareKeys[j],Unpack(cells[j]));string key=Key(r);if(before.ContainsKey(key))throw new ArgumentException("Ambiguous operation identity in snapshot");before.Add(key,r);}foreach(Row r in rows){string key=Key(r);if(after.ContainsKey(key))throw new ArgumentException("Ambiguous current operation identity");after.Add(key,r);}StringBuilder s=new StringBuilder();int added=0,removed=0,changed=0;foreach(var kv in after){Row old;if(!before.TryGetValue(kv.Key,out old)){added++;s.AppendLine("+ "+kv.Value.Get("Operation"));continue;}bool diff=false;foreach(string k in CompareKeys)if(old.Get(k)!=kv.Value.Get(k)){diff=true;s.AppendLine(kv.Value.Get("Operation")+" | "+k+": "+old.Get(k)+" -> "+kv.Value.Get(k));}if(diff)changed++;}foreach(var kv in before)if(!after.ContainsKey(kv.Key)){removed++;s.AppendLine("- "+kv.Value.Get("Operation"));}Put(result,"Text","Added: "+added+" | Removed: "+removed+" | Changed: "+changed+"\r\n"+T("Eşleştirme program + operasyon adına göre; isim değişikliği ekleme/silme görünür. Aynı parçaya ait olduğunu kullanıcı doğrulamalı.","Matched by program + operation name; renames appear as add/remove. User must verify same part.")+"\r\n"+s.ToString());}catch(Exception e){Put(result,"Text",Error(e));}});
        }
        private void BuildProcess(object host){object p=Page(host,T("Proses / otomasyon","Process / automation"));Label(p,T("Şablon tabanlı taslak proses. Geometri tanımaz, operasyon oluşturmaz, post almaz.","Template-based draft process. Does not recognize geometry, create operations or post."),12,10,820,55);object kind=Choice(p,12,75,300,new string[]{T("Delik / diş","Hole / thread"),T("3 eksen freze","3-axis milling"),T("4 / 5 eksen freze","4 / 5-axis milling"),"Turning / VTL","Mill-Turn"});object target=Box(p,"",325,75,300,28,false,false);object result=Box(p,"",12,128,820,350,true,true);Anchor(result,"Top, Left, Right");Button(p,T("Taslak oluştur","Draft plan"),640,69,170,delegate{string[] templates={T("Referans ve bağlama kontrolü\r\nPunta gerekiyorsa\r\nDelik delme\r\nHavşa / pah gerekiyorsa\r\nDiş tipi ve adım doğrulaması\r\nÖlçüm", "Check datum and clamping\r\nSpot if required\r\nDrill\r\nChamfer if required\r\nVerify thread type and lead\r\nInspect"),T("Blank ve bağlama\r\nKaba işleme\r\nAra finiş\r\nFiniş\r\nÇapak ve ölçüm","Stock and fixturing\r\nRough\r\nSemi-finish\r\nFinish\r\nDeburr and inspect"),T("Tezgâh kinematiği\r\nErişim ve indeksleme\r\nKaba / finiş stratejisi\r\nEksen ve çarpışma doğrulaması","Machine kinematics\r\nAccess and indexing\r\nRough / finish strategy\r\nAxis and collision verification"),T("Bağlama ve parça sıfırı\r\nKaba alın / çap\r\nFiniş\r\nKanal / diş gerekiyorsa\r\nÖlçüm","Clamping and datum\r\nRough face / diameter\r\nFinish\r\nGroove / thread if required\r\nInspect"),T("Spindle ve kanal planı\r\nTorna operasyonları\r\nFreze operasyonları\r\nTransfer / senkronizasyon\r\nSimülasyon ve ölçüm","Spindle and channel plan\r\nTurning operations\r\nMilling operations\r\nTransfer / synchronization\r\nSimulation and inspection")};Put(result,"Text",T("TASLAK — mühendis onayı gerekli","DRAFT — engineer approval required")+"\r\n"+TextOf(target)+"\r\n\r\n"+templates[(int)Get(kind,"SelectedIndex")]);});Button(p,T("Taslağı kaydet","Save draft"),12,488,160,delegate{try{string text=TextOf(result);if(text.Trim()=="")throw new ArgumentException("Create a draft first");string path=LocalFile("TibetNX_Process",".txt");File.WriteAllText(path,text,Encoding.UTF8);Put(result,"Text",text+"\r\n\r\n"+path);}catch(Exception e){Put(result,"Text",Error(e));}});}

        private void BuildOverview(object dash)
        {
            int complete=0,missing=0,unknownPath=0,notes=0,flags=0;double total=0,topThree=0;int times=0;
            foreach(Row r in rows){if(r.Get("Status")=="Complete")complete++;if(r.Get("PathExists")=="False")missing++;else if(r.Get("PathExists")!="True")unknownPath++;if(r.Notes.Count>0)notes++;if(Review(r)!="")flags++;double? n=Number(r,"TimeRaw");if(n.HasValue&&n.Value>=0){total+=n.Value;times++;}}
            List<Row> sorted=new List<Row>();foreach(Row r in rows){double? n=Number(r,"TimeRaw");if(n.HasValue&&n.Value>=0)sorted.Add(r);}sorted.Sort(delegate(Row a,Row b){return Number(b,"TimeRaw").Value.CompareTo(Number(a,"TimeRaw").Value);});
            for(int i=0;i<Math.Min(3,sorted.Count);i++)topThree+=Number(sorted[i],"TimeRaw").Value;
            int width=Math.Max(840,(int)Get(dash,"Width")-24),cw=(width-36)/4;
            object[] cards={Metric(dash,12,cw,T("OPERASYONLAR","OPERATIONS"),rows.Count.ToString(Inv),T("CAM koleksiyonu","CAM collection"),Ink,1),Metric(dash,24+cw,cw,T("TAKIM ENVANTERİ","TOOL INVENTORY"),unique.Count.ToString(Inv),T("Tüm takım nesneleri","All tool objects"),Ink,2),Metric(dash,36+2*cw,cw,T("TAMAMLANAN","COMPLETE"),complete+" / "+rows.Count,T("NX operasyon durumu","NX operation status"),Good,3),Metric(dash,48+3*cw,cw,T("İNCELEME İŞARETİ","REVIEW FLAGS"),flags.ToString(Inv),T("Mühendis kontrolü","Engineering review"),flags>0?Warn:Good,4)};
            int chartW=(int)((width-14)*0.66),sideW=width-chartW-14;
            object chart=Control(dash,"Panel","",12,142,chartW,376);Palette(chart,Surface,Ink);
            object health=Control(dash,"Panel","",26+chartW,142,sideW,376);Palette(health,Surface,Ink);
            object title=Label(chart,T("İşleme süresi dağılımı","Machining time distribution"),16,14,chartW-32,28);Put(title,"Font",sectionFont);Anchor(title,"Top, Left, Right");
            object sub=Label(chart,T("En uzun 6 operasyon · ham NX süreleri","Top 6 operations · raw NX time"),16,44,chartW-32,20);Color(sub,"ForeColor",Muted);Put(sub,"Font",smallFont);Anchor(sub,"Top, Left, Right");
            List<object> tracks=new List<object>(),bars=new List<object>();List<double> ratios=new List<double>();List<object> numbers=new List<object>();
            double largest=sorted.Count>0?Number(sorted[0],"TimeRaw").Value:0;
            for(int i=0;i<Math.Min(6,sorted.Count);i++){Row r=sorted[i];double n=Number(r,"TimeRaw").Value;int y=76+i*48;object name=Label(chart,Shown(r,"Operation"),16,y,chartW-172,21);Put(name,"AutoEllipsis",true);Anchor(name,"Top, Left, Right");
                object num=Label(chart,n.ToString("0.00",Inv)+"  ·  "+(total>0?(100*n/total).ToString("0.0",Inv)+"%":"—"),chartW-150,y,134,21);EnumSet(num,"TextAlign","MiddleRight");Put(num,"Font",smallFont);Color(num,"ForeColor",Muted);Anchor(num,"Top, Right");numbers.Add(num);
                object track=Control(chart,"Panel","",16,y+24,chartW-32,8);Palette(track,Line,Line);object bar=Control(track,"Panel","",0,0,Math.Max(0,(int)((chartW-32)*(largest>0?n/largest:0))),8);Palette(bar,i<3?Blue:0x547F8E,i<3?Blue:0x547F8E);tracks.Add(track);bars.Add(bar);ratios.Add(largest>0?n/largest:0);}
            if(sorted.Count==0){object empty=Label(chart,T("Geçerli süre verisi yok.","No valid time data."),16,85,chartW-32,26);Color(empty,"ForeColor",Muted);}
            object ht=Label(health,T("Proje durumu","Project health"),16,14,sideW-32,28);Put(ht,"Font",sectionFont);Anchor(ht,"Top, Left, Right");
            string[] labs={T("Ham toplam süre","Raw total time"),T("İlk 3 operasyonun payı","Top 3 time share"),T("Takım yolu olmayan","Missing toolpaths"),T("Takım yolu belirsiz","Unknown toolpaths"),T("Okuma notlu operasyon","Operations with read notes")};
            string[] vals={times>0?total.ToString("0.00",Inv)+"  ("+times+"/"+rows.Count+")":"—",total>0?(100*topThree/total).ToString("0.0",Inv)+"%":"—",missing.ToString(Inv),unknownPath.ToString(Inv),notes.ToString(Inv)};
            for(int i=0;i<labs.Length;i++){int y=57+i*55;object l=Label(health,labs[i],16,y,sideW-32,18);Put(l,"Font",smallFont);Color(l,"ForeColor",Muted);Anchor(l,"Top, Left, Right");object v=Label(health,vals[i],16,y+19,sideW-32,28);Put(v,"Font",sectionFont);Color(v,"ForeColor",i>=2&&vals[i]!="0"?Warn:Ink);Anchor(v,"Top, Left, Right");}
            object disclaimer=Label(health,T("Süre birimi doğrulanmalı. Üretim onayı değildir.","Verify time units. Not a production approval."),16,340,sideW-32,36);Put(disclaimer,"Font",smallFont);Color(disclaimer,"ForeColor",Muted);Anchor(disclaimer,"Top, Left, Right");
            Event(dash,"Resize",delegate{int w=Math.Max(840,(int)Get(dash,"Width")-24),c=(w-36)/4;for(int i=0;i<cards.Length;i++)Bounds(cards[i],12+i*(c+12),10,c,116);int ch=(int)((w-14)*0.66);Bounds(chart,12,142,ch,376);Bounds(health,26+ch,142,w-ch-14,376);for(int i=0;i<tracks.Count;i++){int tw=ch-32;Bounds(tracks[i],16,100+i*48,tw,8);Bounds(bars[i],0,0,(int)(tw*ratios[i]),8);}});
        }
        private void Build()
        {
            sidebar=Control(form,"Panel","",0,0,232,690);Palette(sidebar,Navy,NavText);Anchor(sidebar,"Top, Bottom, Left");
            object rail=Control(sidebar,"Panel","",231,0,1,690);Palette(rail,Line,Line);Anchor(rail,"Top, Bottom, Left");
            Picture(sidebar,logoImage,15,16,48,48);object brand=Label(sidebar,"TIBET NX",74,15,148,33);Put(brand,"Font",headingFont);Color(brand,"ForeColor",Ink);
            object edition=Label(sidebar,"MANUFACTURING SUITE",75,49,151,20);Put(edition,"Font",smallFont);Color(edition,"ForeColor",0x90ADBB);
            object hr=Control(sidebar,"Panel","",14,80,204,1);Palette(hr,Line,Line);
            navScroll=Control(sidebar,"Panel","",4,90,226,560);Palette(navScroll,Navy,NavText);Put(navScroll,"AutoScroll",true);Anchor(navScroll,"Top, Bottom, Left");
            object foot=Label(sidebar,"JOURNAL  /  v0.22",16,665,200,19);Put(foot,"Font",smallFont);Color(foot,"ForeColor",Muted);Anchor(foot,"Bottom, Left");
            object toolbar=Control(form,"Panel","",232,0,1008,50);Palette(toolbar,Navy,Ink);Anchor(toolbar,"Top, Left, Right");
            object context=Label(toolbar,"NX "+release+"   /   "+units,22,15,390,23);Put(context,"Font",headerFont);Color(context,"ForeColor",NavText);
            object offline=Label(toolbar,"●  OFFLINE",420,15,110,23);Color(offline,"ForeColor",Good);Put(offline,"Font",smallFont);
            object refreshBtn=Button(toolbar,T("Yenile","Refresh"),758,8,128,34,delegate{RequestReload("");});StyleButton(refreshBtn,0x25343E,Ink,false);SetButtonIcon(refreshBtn,15);Anchor(refreshBtn,"Top, Right");
            object langBtn=Button(toolbar,en?"Türkçe":"English",898,8,94,34,delegate{en=!en;changeLanguage=true;Call0(form,"Close");});StyleButton(langBtn,0x25343E,Ink,false);Anchor(langBtn,"Top, Right");
            object sep=Control(form,"Panel","",232,50,1008,1);Palette(sep,Line,Line);Anchor(sep,"Top, Left, Right");
            pageTitle=Label(form,"",254,65,950,39);Put(pageTitle,"Font",headingFont);Anchor(pageTitle,"Top, Left, Right");
            pageSubtitle=Label(form,"",255,105,950,23);Color(pageSubtitle,"ForeColor",Muted);Put(pageSubtitle,"Font",smallFont);Anchor(pageSubtitle,"Top, Left, Right");
            object host=Control(form,"Panel","",242,135,986,520);Anchor(host,"Top, Bottom, Left, Right");
            object tabs=host;object dash=Page(tabs,T("Genel bakış","Overview"));BuildOverview(dash);
            object ops=Page(tabs,T("Operasyonlar","Operations"));Label(ops,T("Ara (ad, takım, tip, program, durum)","Search (name, tool, type, program, status)"),12,10,620,22);search=Box(ops,"",12,35,390,26,false,false);filterMode=Control(ops,"ComboBox","",412,35,240,26);EnumSet(filterMode,"DropDownStyle","DropDownList");foreach(string label in new string[]{T("Tüm operasyonlar","All operations"),T("İnceleme işaretli","Review flagged"),T("Complete dışı","Not complete")})Add(Get(filterMode,"Items"),label);Put(filterMode,"SelectedIndex",0);status=Label(ops,"",670,36,155,24);
            opsList=Table(ops,12,70,815,190,new string[]{T("Operasyon","Operation"),T("Tip","Type"),T("Takım no","Tool no"),"RPM",T("İlerleme","Feed"),T("Birim","Unit"),T("Durum","Status"),T("Süre (ham)","Raw time")},new int[]{220,130,65,75,90,95,80,80});opsDetail=Box(ops,"",12,270,815,154,true,true);ResizeDetails(ops,opsList,opsDetail,70);Event(opsList,"SelectedIndexChanged",delegate{OpSelected();});Event(search,"TextChanged",delegate{FillOps();});Event(filterMode,"SelectedIndexChanged",delegate{FillOps();});FillOps();
            object toolPage=Page(tabs,T("Takımlar","Tools"));Label(toolPage,T("Takım envanteri • Kullanılan / kullanılmayan • Ölçüler: ","Tool inventory • Used / unused • Dimensions: ")+units,12,10,815,25);
            toolSearch=Box(toolPage,"",12,40,285,25,false,false);toolFilter=Control(toolPage,"ComboBox","",310,40,220,26);EnumSet(toolFilter,"DropDownStyle","DropDownList");foreach(string x in new string[]{T("Tüm takımlar","All tools"),T("Kullanılan","Used"),T("Kullanılmayan","Unused"),T("İnceleme gerekli","Review required")})Add(Get(toolFilter,"Items"),x);Put(toolFilter,"SelectedIndex",0);
            toolCount=Label(toolPage,"",545,43,85,25);Button(toolPage,T("CSV aktar","Export CSV"),650,34,150,delegate{ExportTools();});
            toolsList=Table(toolPage,12,85,815,190,new string[]{T("Takım","Tool"),"No",T("Tip","Type"),T("Çap","Diameter"),T("Operasyon","Operations"),T("Kanal","Channel"),T("Ham süre","Raw time"),T("İnceleme","Review")},new int[]{155,50,135,65,75,100,100,260});toolsDetail=Box(toolPage,"",12,285,815,180,true,true);ResizeDetails(toolPage,toolsList,toolsDetail,85);Event(toolsList,"SelectedIndexChanged",delegate{ToolSelected();});Event(toolSearch,"TextChanged",delegate{FillTools();});Event(toolFilter,"SelectedIndexChanged",delegate{FillTools();});FillTools();
            object inspector=Page(tabs,T("İnceleme","Inspector"));Label(inspector,T("Nominal parametre karşılaştırması ve inceleme işaretleri — üretim onayı değildir.","Nominal parameter comparisons and review flags — not production approval."),12,12,815,35);object reviewTable=Table(inspector,12,55,815,368,new string[]{T("Operasyon","Operation"),T("İnceleme notu","Review note"),T("Nominal değerler","Nominal values")},new int[]{220,300,300});Anchor(reviewTable,"Top, Bottom, Left, Right");foreach(Row r in rows)TableRow(reviewTable,new string[]{Shown(r,"Operation"),Review(r)==""?T("İşaret yok","No flag"):Review(r),Nominal(r)});
            object previewPage=Page(tabs,T("F önizleme","Feed preview"));Label(previewPage,T("Operasyonlar sekmesindeki mevcut filtreye göre aritmetik önizleme. NX'e yazılmaz.","Arithmetic preview for current Operations filter. Never writes to NX."),12,10,815,35);Label(previewPage,T("Değişim (%)","Change (%)"),12,52,130,25);previewInput=Box(previewPage,"0",145,48,105,25,false,false);Button(previewPage,T("Önizle","Preview"),265,45,125,delegate{Preview();});previewStatus=Label(previewPage,"",410,52,405,25);previewTable=Table(previewPage,12,90,815,333,new string[]{T("Operasyon","Operation"),T("Eski F","Old F"),T("Yeni F","New F"),T("Birim","Unit"),T("Not","Note")},new int[]{220,80,80,100,320});Anchor(previewTable,"Top, Bottom, Left, Right");Event(previewInput,"TextChanged",delegate{ClearPreview();});ClearPreview();
            object calc=Page(tabs,T("Kesme hesapları","Cutting calculations"));Calculator(calc,10,T("Frezeleme – nominal, metrik","Milling – nominal, metric"),new string[]{"D (mm)","n (rpm)","Vf (mm/min)","z"},new string[]{"10","3000","1000","2"},delegate(double[] v){if(v[3]!=Math.Floor(v[3]))throw new ArgumentException("z must be an integer");return "Vc = "+F(Math.PI*v[0]*v[1]/1000)+" m/min   |   fz = "+F(v[2]/v[1]/v[3])+" mm/tooth";});
            Calculator(calc,148,T("Tornalama – sabit çap, metrik","Turning – fixed diameter, metric"),new string[]{"D (mm)","Vc (m/min)","fn (mm/rev)"},new string[]{"200","150","0.2"},delegate(double[] v){double n=1000*v[1]/(Math.PI*v[0]);return "n = "+F(n)+" rpm   |   Vf = "+F(n*v[2])+" mm/min";});
            Calculator(calc,286,T("Kılavuz – teorik senkron ilerleme","Tapping – theoretical synchronous feed"),new string[]{"n (rpm)","Lead (mm/rev)"},new string[]{"200","1.5"},delegate(double[] v){return "Vf = "+F(v[0]*v[1])+" mm/min   |   fn = "+F(v[1])+" mm/rev";});
            object rot=Page(tabs,T("Döner eksen","Rotary axis"));Calculator(rot,10,T("Saf döner hareket – sabit işleme çapı","Pure rotary motion – constant machining diameter"),new string[]{"D (mm)","Vf (mm/min)"},new string[]{"2000","500"},delegate(double[] v){double n=v[1]/(Math.PI*v[0]);return F(n*360)+" deg/min   |   "+F(n)+" rev/min";});
            Calculator(rot,155,T("Ortak açısal hız – referans yarıçapına dönüşüm","Common angular speed – reference radius conversion"),new string[]{"R cut (mm)","R ref (mm)","V cut (mm/min)"},new string[]{"1000","500","500"},delegate(double[] v){return "V ref = "+F(v[2]*v[1]/v[0])+" mm/min   |   omega = "+F(v[2]/v[0]*180/Math.PI)+" deg/min";});
            Label(rot,T("Yalnızca aynı açısal hızda sabit yarıçaplı saf dönme içindir. NX F alanı, TCP/RTCP, G93/G94/G95, postprocessor ve tezgâh kinematiği doğrulanmadan NC'ye aktarılmaz.","Only for pure rotation at fixed radii and common angular speed. Do not transfer to NC before validating NX feed field, TCP/RTCP, G93/G94/G95, postprocessor and machine kinematics."),12,305,815,92);
            object report=Page(tabs,T("Rapor","Report"));Label(report,T("Gelişmiş HTML raporu oluşturuldu. Yerel tarayıcıda açabilirsin.","Advanced HTML report created. Open in a local browser."),12,15,810,45);object path=Box(report,file,12,65,810,45,true,true);Button(report,T("Yolu seç","Select path"),12,120,145,delegate{Call0(path,"Focus");Call0(path,"SelectAll");});Label(report,T("Ctrl+C ile kopyala. Rapor CAM verisi içerir; kurum dışına izinsiz aktarma. HTML raporunda Pareto, nominal değer karşılaştırması ve güvenli aritmetik ilerleme önizlemesi korunmuştur.","Copy using Ctrl+C. Report contains CAM data; keep within authorized systems. HTML retains Pareto, nominal comparisons and restricted arithmetic feed preview."),12,168,810,110);
            BuildProfiles(tabs);BuildAdvancedCalc(tabs);BuildBatchReview(tabs);BuildNC(tabs);BuildDocs(tabs);BuildProcess(tabs);
            BuildEditPage(tabs);
            OrganizeNavigation();
            object bottom=Control(form,"Panel","",232,655,1008,35);Palette(bottom,Navy,Ink);Anchor(bottom,"Bottom, Left, Right");
            object footer=Label(bottom,T("Yerel çalışma  ·  Kontrollü test düzenleme","Local workspace  ·  Controlled test edit"),22,9,720,20);Color(footer,"ForeColor",Muted);Put(footer,"Font",smallFont);
            object closeBtn=Button(bottom,T("Kapat","Close"),898,3,94,29,delegate{Call0(form,"Close");});StyleButton(closeBtn,0x25343E,Ink,false);Anchor(closeBtn,"Bottom, Right");SelectPage(0);
            if(!string.IsNullOrEmpty(startupNotice)){SelectPage(pages.Count-1);Put(editInfo,"Text",startupNotice);editBlocked=true;Put(editApply,"Enabled",false);}
        }
        private void FitToScreen()
        {try{object screen=forms.GetType("System.Windows.Forms.Screen",true).GetProperty("PrimaryScreen",BindingFlags.Public|BindingFlags.Static).GetValue(null,null);object area=Get(screen,"WorkingArea"),size=Get(form,"Size");int aw=(int)Get(area,"Width"),ah=(int)Get(area,"Height");Type st=size.GetType();int w=Math.Min((int)Get(size,"Width"),Math.Max(1,aw-16)),h=Math.Min((int)Get(size,"Height"),Math.Max(1,ah-12));Put(form,"MinimumSize",Activator.CreateInstance(st,new object[]{Math.Min(1100,w),Math.Min(650,h)}));Put(form,"Size",Activator.CreateInstance(st,new object[]{w,h}));}catch{}}
        public void Show(){do{changeLanguage=false;form=New("Form");try{
            pages.Clear();navButtons.Clear();navMarkers.Clear();pageNames.Clear();uiAssets.Clear();iconImages=null;rowImageList=null;
            Put(form,"Text","Tibet NX | Manufacturing Studio v0.22");EnumSet(form,"StartPosition","CenterScreen");EnumSet(form,"FormBorderStyle","Sizable");Put(form,"MaximizeBox",true);Put(form,"MinimizeBox",false);EnumSet(form,"AutoScaleMode","None");
            themeFont=MakeFont(form,10f,false);headingFont=MakeFont(form,19f,true);metricFont=MakeFont(form,25f,true);smallFont=MakeFont(form,9f,false);headerFont=MakeFont(form,10f,true);sectionFont=MakeFont(form,13f,true);Put(form,"Font",themeFont);Palette(form,Background,Ink);
            object sz=Get(form,"ClientSize");Type st=sz.GetType();Put(form,"ClientSize",Activator.CreateInstance(st,new object[]{1240,690}));previewTable=null;previewStatus=null;try{LoadVisuals();}catch{iconImages=null;logoImage=null;rowImageList=null;}Build();FitToScreen();Call0(form,"ShowDialog");
        }finally{((IDisposable)form).Dispose();for(int i=uiAssets.Count-1;i>=0;i--)try{uiAssets[i].Dispose();}catch{}uiAssets.Clear();foreach(object f in new object[]{themeFont,headingFont,metricFont,smallFont,headerFont,sectionFont})if(f is IDisposable)((IDisposable)f).Dispose();themeFont=null;headingFont=null;metricFont=null;smallFont=null;}}while(changeLanguage);}

    }

    public static void Main(string[] args)
    {
        Session session=Session.GetSession(); ListingWindow lw=session.ListingWindow; lw.Open(); lw.WriteLine("TIBET NX | v0.22 | BATCH TEST EDIT");
        bool reload; string notice=""; do { reload=false;
        try{
            Part p=session.Parts.Work;if(p==null){lw.WriteLine("No work part.");return;}CAM.CAMSetup setup=p.CAMSetup;if(setup==null){lw.WriteLine("No CAM setup. Open a Manufacturing test part.");return;}
            List<Row> rows=new List<Row>();Dictionary<Tag,Row> tools=new Dictionary<Tag,Row>();
            foreach(CAM.Operation op in setup.CAMOperationCollection){try{rows.Add(ReadOp(op,setup,tools,true));}catch(Exception e){Row r=new Row();Direct(r,"Operation",()=>op.Name);r.Set("Notes",Error(e));r.Note(Error(e));rows.Add(r);}}
            string dir=PathForReport();Directory.CreateDirectory(dir);string file=System.IO.Path.Combine(dir,"TibetNX_v022_Operations_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+"_"+Guid.NewGuid().ToString("N").Substring(0,8)+".html");
            string units=p.PartUnits.ToString();Report(file,rows,units,session.FullReleaseNumber,tools.Count);
            lw.WriteLine("NX: "+session.FullReleaseNumber+" | CLR: "+Environment.Version+" | part units: "+units);
            lw.WriteLine("Operations: "+rows.Count+" | unique tool objects: "+tools.Count);
            foreach(string k in new string[]{"Status","PathExists","RPM","CutFeed","FeedUnit","ToolNo","Diameter","Tolerance0","PartStock","TimeRaw"}){int n=0;foreach(Row r in rows)if(r.Get(k)!="")n++;lw.WriteLine(k+": "+n+"/"+rows.Count);}
            lw.WriteLine("Total time (raw): "+Total(rows,"TimeRaw"));lw.WriteLine("Local HTML report (contains CAM data; do not share without permission):");lw.WriteLine(file);lw.WriteLine("Opening optional modal workspace. HTML report retains nominal checks, Pareto and restricted feed preview. No automatic browser launch or network request.");lw.WriteLine("Snapshot read only. Explicit test edit available; no automatic generation, posting or saving.");
            string inventoryNotice="Takım envanteri / Tool inventory: CAMGroupCollection (current CAM setup, not external library). Unused = no reference in scanned operations.";
            try{foreach(CAM.NCGroup g in setup.CAMGroupCollection.ToArray()){CAM.Tool t=g as CAM.Tool;if(t==null||tools.ContainsKey(t.Tag))continue;Row tr=ReadTool(t,setup,true);tr.ToolId=tools.Count+1;tools.Add(t.Tag,tr);}}catch(Exception ex){inventoryNotice="Tool inventory partial: "+Error(ex);}
            List<Row> inventory=new List<Row>(tools.Values);inventory.Sort(delegate(Row a,Row b){return a.ToolId.CompareTo(b.ToolId);});lw.WriteLine(inventoryNotice+" Objects: "+inventory.Count);
            try{Dashboard dashboard=new Dashboard(rows,units,session.FullReleaseNumber,file,p.Tag,notice,inventory,inventoryNotice);dashboard.Show();reload=dashboard.ReloadRequested;notice=dashboard.ReloadNotice;lw.WriteLine("Dashboard closed normally.");}catch(Exception uiError){lw.WriteLine("Optional dashboard failed: "+Error(uiError));lw.WriteLine("HTML report remains available: "+file);}
        }catch(Exception e){lw.WriteLine("Tibet NX error: "+Error(e));}
        }while(reload);
    }
    private static string PathForReport(){return System.IO.Path.Combine(System.IO.Path.GetTempPath(),"TibetNX");}
    public static int GetUnloadOption(string dummy){return (int)Session.LibraryUnloadOption.Immediately;}
}
