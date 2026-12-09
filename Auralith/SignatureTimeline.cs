using System.IO;
using System.Text.Json;
partial class Wolf {
 sealed record SignatureListenEvent(DateTimeOffset At,string Provider,string TrackId,string Title,string Artist,string Kind);
 List<SignatureListenEvent>? signatureTimeline;
 string signatureTimelineKey="";
 bool signatureTimelinePlaying,signatureTimelineDirty;
 long signatureTimelineWrite;
 string SignatureTimelinePath=>Path.Combine(dir,"signature-timeline.json");
 static List<SignatureListenEvent> SignaturePruneTimeline(IEnumerable<SignatureListenEvent> values,DateTimeOffset now)=>values.Where(x=>x!=null&&x.At>=now.AddDays(-180)&&x.At<=now.AddMinutes(5)&&(x.Provider=="local"||x.Provider=="opentune")&&x.TrackId.Length is >0 and <=256&&x.Title.Length is >0 and <=400&&x.Artist.Length<=400&&(x.Kind=="start"||x.Kind=="resume")).OrderBy(x=>x.At).TakeLast(5000).ToList();
 List<SignatureListenEvent> SignatureTimelineLoad(){
  if(signatureTimeline!=null)return signatureTimeline;
  try{if(File.Exists(SignatureTimelinePath)&&new FileInfo(SignatureTimelinePath).Length<=12_000_000)signatureTimeline=SignaturePruneTimeline(JsonSerializer.Deserialize<List<SignatureListenEvent>>(File.ReadAllText(SignatureTimelinePath))??new(),DateTimeOffset.UtcNow);}
  catch(Exception ex){Log("timeline load",ex);}
  return signatureTimeline??=new();
 }
 static string TimelineText(string value)=>value.Length<=400?value:value[..400];
 void SignatureTimelineResetObservation(){signatureTimelineKey="";signatureTimelinePlaying=false;}
 void SignatureTimelineObserve(bool active,string title,string artist){
  if(!historyEnabled||signaturePrivate){SignatureTimelineResetObservation();return;}
  string provider=openTuneActive?"opentune":localTrack!=null?"local":"";
  string id=provider=="opentune"?openTuneTrackId:provider=="local"?localTrack?.id??"":"";
  if(provider==""||id==""||id.Length>256||string.IsNullOrWhiteSpace(title)){SignatureTimelineResetObservation();return;}
  string next=provider+":"+id;
  if(active&&(!signatureTimelinePlaying||next!=signatureTimelineKey)){
   var list=SignatureTimelineLoad();var now=DateTimeOffset.UtcNow;var kind=next==signatureTimelineKey?"resume":"start";
   if(list.Count==0||list[^1].TrackId!=id||list[^1].Provider!=provider||now-list[^1].At>TimeSpan.FromSeconds(2)){list.Add(new(now,provider,id,TimelineText(title),TimelineText(artist),kind));signatureTimelineDirty=true;}
  }
  signatureTimelineKey=next;signatureTimelinePlaying=active;
  if(signatureTimelineDirty&&Environment.TickCount64-signatureTimelineWrite>=15000)SignatureTimelineFlush();
 }
 void SignatureTimelineFlush(){if(!signatureTimelineDirty||signatureTimeline==null)return;try{signatureTimeline=SignaturePruneTimeline(signatureTimeline,DateTimeOffset.UtcNow);Directory.CreateDirectory(dir);string tmp=SignatureTimelinePath+".tmp";File.WriteAllText(tmp,JsonSerializer.Serialize(signatureTimeline));File.Move(tmp,SignatureTimelinePath,true);signatureTimelineDirty=false;signatureTimelineWrite=Environment.TickCount64;}catch(Exception ex){Log("timeline save",ex);}}
 void SignatureTimelineClear(){try{File.Delete(SignatureTimelinePath);File.Delete(SignatureTimelinePath+".tmp");signatureTimeline=new();signatureTimelineDirty=false;SignatureTimelineResetObservation();}catch(Exception ex){Notice("Impossibile cancellare Time Machine: "+ex.Message);}}
 static object SignatureMoments(IEnumerable<SignatureListenEvent> events,DateTimeOffset now){var from=now.ToLocalTime().Date.AddDays(-6);var days=events.Where(x=>x.At.ToLocalTime().Date>=from&&x.At<=now).ToArray();var starts=days.Where(x=>x.Kind=="start").ToArray();return new{from=from.ToString("yyyy-MM-dd"),to=now.ToLocalTime().ToString("yyyy-MM-dd"),starts=starts.Length,resumes=days.Length-starts.Length,unique=starts.Select(x=>x.Provider+":"+x.TrackId).Distinct().Count(),artists=starts.Where(x=>x.Artist!="").GroupBy(x=>x.Artist,StringComparer.OrdinalIgnoreCase).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key).Take(5).Select(g=>new{name=g.Key,count=g.Count()}),tracks=starts.GroupBy(x=>x.Provider+":"+x.TrackId).OrderByDescending(g=>g.Count()).Take(5).Select(g=>new{title=g.Last().Title,artist=g.Last().Artist,count=g.Count()})};}
 void SignatureTimelineCommand(JsonElement r){
  try{string action=FS(r,"action");if(action=="moments"){Send(new{type="signatureMoments",result=SignatureMoments(SignaturePruneTimeline(SignatureTimelineLoad(),DateTimeOffset.UtcNow),DateTimeOffset.UtcNow)});return;}if(action!="read"&&action!="export")throw new InvalidOperationException("Comando Time Machine non valido");var list=SignaturePruneTimeline(SignatureTimelineLoad(),DateTimeOffset.UtcNow);string month=FS(r,"month");if(month.Length!=7||!DateTime.TryParseExact(month+"-01","yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out _))throw new InvalidOperationException("Mese non valido");var rows=list.Where(x=>x.At.ToLocalTime().ToString("yyyy-MM")==month).Reverse().ToArray();if(action=="export"){var dlg=new Microsoft.Win32.SaveFileDialog{FileName="Auralith-Time-Machine-"+month+".json",Filter="JSON (*.json)|*.json",DefaultExt=".json"};if(dlg.ShowDialog(this)==true){File.WriteAllText(dlg.FileName,JsonSerializer.Serialize(rows,new JsonSerializerOptions{WriteIndented=true}));Notice("Time Machine esportata");}}else Send(new{type="signatureTimeline",month,items=rows.Take(500).Select(x=>new{at=x.At,provider=x.Provider,title=x.Title,artist=x.Artist,kind=x.Kind}),count=rows.Length});}
  catch(Exception ex){Send(new{type="signatureTimeline",error=ex.Message});}
 }
 static void VerifySignatureTimeline(){var now=DateTimeOffset.UtcNow;var valid=new SignatureListenEvent(now,"local","a","Title","Artist","start");var list=SignaturePruneTimeline(new[]{valid,valid with{At=now.AddDays(-181)},valid with{At=now.AddMinutes(6)},valid with{Provider="invalid"},valid with{Kind="invalid"}},now);if(list.Count!=1||list[0]!=valid||SignaturePruneTimeline(Enumerable.Repeat(valid,5001),now).Count!=5000)throw new InvalidOperationException("Timeline retention test failed");}
}
