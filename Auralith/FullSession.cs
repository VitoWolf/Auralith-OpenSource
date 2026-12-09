using System.IO;
using System.Text.Json;
using System.Windows.Threading;

partial class Wolf {
 sealed record FullSession(string Provider,string Id,string Title,string Artist,string Album,string Art,double Position,double Duration,SignatureOnlineQueue? Queue=null);
 FullSession? fullSession;
 bool fullAwaiting,fullRestoring,fullSeekSent,fullSessionClosing;
 long fullLastWrite,fullDeadline;
 DispatcherTimer? fullResumeTimer;
 string FullSessionPath=>Path.Combine(dir,"last-session.json");
 static string FS(JsonElement x,string name)=>x.ValueKind==JsonValueKind.Object&&x.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()??"":"";
 static double FN(JsonElement x,string name)=>x.ValueKind==JsonValueKind.Object&&x.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetDouble(out var n)&&double.IsFinite(n)?n:0;
 static bool FF(JsonElement x,string name)=>x.ValueKind==JsonValueKind.Object&&x.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.True;
 static bool FullValid(FullSession? x)=>x!=null&&(x.Provider=="online"||x.Provider=="local")&&!string.IsNullOrWhiteSpace(x.Id)&&x.Id.Length<=256&&!string.IsNullOrWhiteSpace(x.Title)&&x.Art!=null&&x.Art.Length<=8_000_000&&double.IsFinite(x.Position)&&double.IsFinite(x.Duration)&&x.Position>=0&&x.Duration>0&&x.Position<=x.Duration+1&&(x.Queue==null||x.Provider=="online"&&SignatureOnlineValid(x.Queue,x.Id));
 static FullSession? FullRead(string path){try{if(!File.Exists(path)||new FileInfo(path).Length>12_000_000)return null;var x=JsonSerializer.Deserialize<FullSession>(File.ReadAllText(path));return FullValid(x)?x:null;}catch{return null;}}
 static void FullWrite(string path,FullSession x){Directory.CreateDirectory(Path.GetDirectoryName(path)!);var tmp=path+".tmp";File.WriteAllText(tmp,JsonSerializer.Serialize(x));File.Move(tmp,path,true);}
 void LoadFullSession(){fullSession=FullRead(FullSessionPath);fullAwaiting=fullSession!=null;}
 void FlushFullSession(){if(fullSession==null||!FullValid(fullSession))return;try{FullWrite(FullSessionPath,fullSession);fullLastWrite=Environment.TickCount64;}catch(Exception ex){Log("full session memory",ex);}}
 void CloseFullSession(){
  fullSessionClosing=true;SignatureCancelOnlineLookup();fullResumeTimer?.Stop();
  if(!signaturePrivate&&!fullRestoring&&localTrack is {} track&&localReader is {} reader&&fullSession is {} saved&&saved.Provider=="local"&&saved.Id==track.id){try{fullSession=saved with{Position=Math.Clamp(reader.CurrentTime.TotalSeconds,0,saved.Duration)};}catch{}}
  FlushFullSession();
 }
 void ShowFullSession(){if(!fullAwaiting||fullSession is not {} x)return;web.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(new{type="media",id=x.Id,title=x.Title,artist=x.Artist,album=x.Album,art=x.Art,position=x.Position,duration=x.Duration,source="Ultima sessione",playing=false,lyrics=""}));}
 void CancelFullResumeForCommand(string cmd,JsonElement r){
  string action=FS(r,"action");if(cmd is "next" or "prev" or "historyReplay" or "sourceSelect" ||cmd=="opentune"&&action is "play" or "playMany" or "playCollection" or "queuePlay" or "playHistory" or "playlistPlay" or "next" or "previous" or "stop" or "shutdown"||cmd=="fusion"&&action is "play" or "playIds" or "playList" or "queuePlay" or "stop")SignatureResetRecovery();
  if(!fullAwaiting&&!fullRestoring)return;
  if(cmd is "next" or "prev" or "historyReplay" or "sourceSelect"||(cmd=="opentune"&&action is "play" or "playMany" or "playCollection" or "queuePlay" or "playHistory" or "playlistPlay" or "next" or "previous" or "stop" or "shutdown" or "clearQueue" or "queueRemove" or "queueMove" or "enqueue" or "playNext")||(cmd=="fusion"&&action is "play" or "playList" or "playIds" or "queuePlay" or "stop")){fullAwaiting=fullRestoring=false;SignatureCancelOnlineLookup();fullResumeTimer?.Stop();}
 }
 async Task ResumeFullSession(){
  if(fullSessionClosing||fullRestoring||fullSession is not {} x)return;
  SignatureCancelOnlineLookup();int epoch=signatureOnlineResumeEpoch;
  fullAwaiting=false;fullRestoring=true;fullSeekSent=false;fullDeadline=Environment.TickCount64+25000;
  fullResumeTimer??=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(1)};fullResumeTimer.Tick-=FullTimeout;fullResumeTimer.Tick+=FullTimeout;fullResumeTimer.Start();
  Notice("Ripristino ultima sessione…");
  try{
   if(x.Provider=="local"){
    FusionLoad();FusionGet(x.Id);int index=fusionState.queue.IndexOf(x.Id);if(index<0){fusionState.queue.Insert(0,x.Id);index=0;}
    await FusionPlayAt(index,Math.Clamp(x.Position,0,Math.Max(0,x.Duration-.5)),true,false);
   }else{
    if(localTrack!=null)FusionStop();
    if(session!=null&&!IsInternalMediaSession(session)){try{if(session.GetPlaybackInfo().PlaybackStatus==Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)await session.TryPauseAsync();}catch{}}
    if(!SignatureResumeCurrent(epoch,signatureOnlineResumeEpoch,fullRestoring,fullSessionClosing))return;
    bool restored=await SignatureRestoreOnlineQueue(x,epoch);
    if(!SignatureResumeCurrent(epoch,signatureOnlineResumeEpoch,fullRestoring,fullSessionClosing))return;
    if(!restored){
     if(x.Queue is {Ids:{Length:>1}}&&!signaturePrivate)Notice("Coda non risolta integralmente: ripristino soltanto il brano salvato.");
     fullDeadline=Environment.TickCount64+25000;using var fallback=JsonDocument.Parse(JsonSerializer.Serialize(new{id=x.Id,title=x.Title,artist=x.Artist}));OpenTuneWrite("playHistory",fallback.RootElement);
    }
   }
  }catch(Exception ex){if(SignatureResumeCurrent(epoch,signatureOnlineResumeEpoch,fullRestoring,fullSessionClosing))FullResumeFailed(ex.Message);}
 }
 void FullTimeout(object? sender,EventArgs e){if(!fullRestoring){fullResumeTimer?.Stop();return;}if(Environment.TickCount64>=fullDeadline)FullResumeFailed("Ripristino non confermato. Premi Play per riprovare.");}
 void FullResumeFailed(string error){bool stopOnline=fullRestoring&&fullSession?.Provider=="online";SignatureCancelOnlineLookup();fullRestoring=false;fullAwaiting=true;fullResumeTimer?.Stop();if(openTuneActive||stopOnline){var saved=signatureRecovery;OpenTuneStopPlayback();signatureRecovery=saved;}Notice(error);ShowFullSession();SignatureSendRecovery();}
 static bool FullSeekReady(FullSession x,string provider,string id,double duration,bool playing)=>x.Provider==provider&&x.Id==id&&duration>0&&playing;
 void PostFullJson(string json){
  if(web.CoreWebView2==null||fullSessionClosing)return;
  if(!json.Contains("\"type\":\"media\"",StringComparison.Ordinal)){web.CoreWebView2.PostWebMessageAsJson(json);return;}
  try{
   using var doc=JsonDocument.Parse(json);var d=doc.RootElement;
   if(FS(d,"type")=="media"){
    string id=FS(d,"id"),source=FS(d,"source"),provider=source=="Auralith Local"&&localTrack!=null?"local":openTuneActive&&id==openTuneTrackId?"online":"",name=FS(d,"title");
    double len=FN(d,"duration"),pos=FN(d,"position");bool isPlaying=FF(d,"playing");
    if(fullAwaiting){if(provider==""||!isPlaying)return;fullAwaiting=false;}
    if(fullRestoring&&fullSession is {} x){
     if(provider!=x.Provider||id!=x.Id)return;
     if(provider=="online"){
      double target=Math.Clamp(x.Position,0,Math.Max(0,len-.5));
      if(!fullSeekSent){if(!FullSeekReady(x,provider,id,len,isPlaying))return;using var seek=JsonDocument.Parse(JsonSerializer.Serialize(new{value=target}));OpenTuneWrite("seek",seek.RootElement);fullSeekSent=true;return;}
      if(len<=0||Math.Abs(pos-target)>3)return;
     }
     fullRestoring=fullAwaiting=false;fullResumeTimer?.Stop();
    }
    if(!signaturePrivate&&provider!=""&&id!=""&&len>0&&!string.IsNullOrWhiteSpace(name)){
     var prior=fullSession;var image=FS(d,"art");if(image.Length>8_000_000)image="";if(image==""&&prior?.Id==id&&prior.Provider==provider)image=prior.Art;
     var queue=provider=="online"&&SignatureOnlineValid(signatureOnlineObserved,id)?signatureOnlineObserved:null;
     var candidate=new FullSession(provider,id,name,FS(d,"artist"),FS(d,"album"),image,Math.Clamp(pos,0,len),len,queue);
     if(FullValid(candidate)){fullSession=candidate;if(prior?.Id!=id||prior.Provider!=provider||Environment.TickCount64-fullLastWrite>=5000)FlushFullSession();}
    }
   }
  }catch(Exception ex){Log("full media bridge",ex);}
  SignatureWidgetMedia(json);web.CoreWebView2.PostWebMessageAsJson(json);
 }
 async Task VerifyFullSessionStorage(){
  var folder=Path.Combine(Path.GetTempPath(),"auralith-full-memory-"+Guid.NewGuid().ToString("N"));var path=Path.Combine(folder,"session.json");
  var sample=new FullSession("online","qa","Session QA","Artist QA","Album QA","",75.25,200);
  try{
   FullWrite(path,sample);if(FullRead(path)!=sample||File.Exists(path+".tmp"))throw new InvalidOperationException("Online session roundtrip failed");
   var queued=sample with{Id="ABCDEFGHIJK",Queue=new SignatureOnlineQueue(new[]{"abcdefghijk","ABCDEFGHIJK"},1)};FullWrite(path,queued);var reread=FullRead(path);if(reread?.Id!=queued.Id||!SignatureOnlineEqual(reread.Queue,queued.Queue))throw new InvalidOperationException("Online queue storage failed");
   var local=sample with{Provider="local",Position=42};FullWrite(path,local);if(FullRead(path)!=local)throw new InvalidOperationException("Local session roundtrip failed");
   if(!FullSeekReady(sample,"online","qa",200,true)||FullSeekReady(sample,"online","other",200,true)||FullSeekReady(sample,"online","qa",0,true)||FullSeekReady(sample,"online","qa",200,false))throw new InvalidOperationException("Resume seek guard failed");
   FullWrite(path,sample with{Position=999});if(FullRead(path)!=null)throw new InvalidOperationException("Invalid session accepted");File.WriteAllText(path,"broken");if(FullRead(path)!=null)throw new InvalidOperationException("Corrupt session accepted");
   var prior=fullSession;bool awaiting=fullAwaiting;
   try{fullSession=sample;fullAwaiting=true;ShowFullSession();
    string result="";
    for(int attempt=0;attempt<30;attempt++){
     await Task.Delay(100);
     result=await web.CoreWebView2.ExecuteScriptAsync("(()=>{const b=document.getElementById('play'),seek=document.getElementById('seek');return {title:document.getElementById('title').textContent,elapsed:document.getElementById('elapsed').textContent,position:Number(seek.value),duration:Number(seek.max),paused:media.playing===false,playIcon:b.querySelector('path')?.getAttribute('d')==='M8 5v14l11-7z'}})()");
     using var observed=JsonDocument.Parse(result);var ui=observed.RootElement;
     if(FS(ui,"title")=="Session QA"&&FS(ui,"elapsed")=="1:15"&&Math.Abs(FN(ui,"position")-75.25)<=1&&FN(ui,"duration")==200&&FF(ui,"paused")&&FF(ui,"playIcon"))break;
     if(attempt==29)throw new InvalidOperationException("Restored track not visible in transport: "+result);
    }
   }finally{fullSession=prior;fullAwaiting=awaiting;if(awaiting)ShowFullSession();}
  }finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
 }
}
