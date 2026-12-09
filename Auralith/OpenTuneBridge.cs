using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Threading;

partial class Wolf {
 Process? openTuneProcess;
 StreamWriter? openTuneInput;
 readonly object openTuneGate = new();
 volatile bool openTuneActive;
 volatile bool openTuneReady;
 string openTuneTrackId = "";
 string openTuneLastVolume = "0.8";
 string openTuneArtworkKey = "", openTuneCachedArt = "", openTuneLyrics = "", openTuneOriginalArt = "";
 bool openTuneHistoryRequested;
 string OpenTuneArtworkDir => Path.Combine(dir,"OpenTuneArtwork");
 void InitOpenTuneArtwork(Microsoft.Web.WebView2.Core.CoreWebView2 view){
  Directory.CreateDirectory(OpenTuneArtworkDir);
  view.SetVirtualHostNameToFolderMapping("artwork.wolf.local",OpenTuneArtworkDir,Microsoft.Web.WebView2.Core.CoreWebView2HostResourceAccessKind.Allow);
 }

 string OpenTuneImageRoot => Path.Combine(AppContext.BaseDirectory,"engine","OpenTune");
 string OpenTuneExe => Path.Combine(OpenTuneImageRoot,"OpenTune.exe");
 string OpenTuneData => Path.Combine(dir,"OpenTuneData");

 void OpenTuneLog(string message) {
  try {
   Directory.CreateDirectory(dir);
   File.AppendAllText(Path.Combine(dir,"opentune-bridge.log"),DateTimeOffset.Now.ToString("O")+" "+message+Environment.NewLine);
  } catch { }
 }

 // The desktop engine loads these flags under its own user.home before playback.
 // Preserve configured add-ons, but never silently substitute a different recording.
 void EnforceOriginalOpenTuneSource()=>WriteOriginalSourcePolicy(OpenTuneData);
 static void WriteOriginalSourcePolicy(string dataDir){
  string path=Path.Combine(dataDir,".opentune","sources.json");
  Directory.CreateDirectory(Path.GetDirectoryName(path)!);
  JsonObject settings=File.Exists(path)?JsonNode.Parse(File.ReadAllText(path))?.AsObject()??throw new InvalidDataException("Configurazione sorgenti non valida"):new JsonObject();
  if(settings["jioSaavn"]?.GetValue<bool>()==false&&settings["lossless"]?.GetValue<bool>()==false)return;
  settings["jioSaavn"]=false;settings["lossless"]=false;
  string temp=path+".auralith.tmp";File.WriteAllText(temp,settings.ToJsonString());File.Move(temp,path,true);
 }
 static void VerifyOriginalSourcePolicy(){
  string temp=Path.Combine(Path.GetTempPath(),"auralith-source-test-"+Guid.NewGuid().ToString("N"));
  try{
   string file=Path.Combine(temp,".opentune","sources.json");Directory.CreateDirectory(Path.GetDirectoryName(file)!);
   var fixture=new JsonObject{["sources"]=new JsonArray(new JsonObject{["id"]="kept"}),["jioSaavn"]=true,["lossless"]=true};
   File.WriteAllText(file,fixture.ToJsonString());WriteOriginalSourcePolicy(temp);
   var result=JsonNode.Parse(File.ReadAllText(file))!.AsObject();
   if(result["jioSaavn"]!.GetValue<bool>()||result["lossless"]!.GetValue<bool>()||result["sources"]![0]!["id"]!.GetValue<string>()!="kept")throw new InvalidOperationException("Original source policy failed");
   string original=File.ReadAllText(file);WriteOriginalSourcePolicy(temp);if(File.ReadAllText(file)!=original)throw new InvalidOperationException("Source policy not idempotent");
  }finally{if(Directory.Exists(temp))Directory.Delete(temp,true);}
 }
 void OpenTuneEnsureStarted() {
  lock(openTuneGate) {
   if(openTuneProcess is { HasExited:false }) return;
   if(!File.Exists(OpenTuneExe)) throw new InvalidOperationException("Motore OpenTune non installato. Esegui una build completa di Auralith con il componente OpenTune.");
   Directory.CreateDirectory(OpenTuneData);
   EnforceOriginalOpenTuneSource();
   var start=new ProcessStartInfo(OpenTuneExe) {
    WorkingDirectory=OpenTuneImageRoot,
    UseShellExecute=false,
    CreateNoWindow=true,
    WindowStyle=ProcessWindowStyle.Hidden,
    RedirectStandardInput=true,
    RedirectStandardOutput=true,
    RedirectStandardError=true
   };
   start.ArgumentList.Add("--auralith-bridge");
   start.ArgumentList.Add("--data-dir");
   start.ArgumentList.Add(OpenTuneData);
   string existing=start.Environment.TryGetValue("JAVA_TOOL_OPTIONS",out var prior)?prior??"":"";
   string memory="-Xms32m -Xmx384m -XX:MaxMetaspaceSize=128m -XX:+UseG1GC";
   start.Environment["JAVA_TOOL_OPTIONS"]=(existing+" "+memory).Trim();
   var process=new Process{StartInfo=start,EnableRaisingEvents=true};
   process.OutputDataReceived+=(_,e)=>{if(!string.IsNullOrWhiteSpace(e.Data))OpenTuneReceive(e.Data);};
   process.ErrorDataReceived+=(_,e)=>{if(!string.IsNullOrWhiteSpace(e.Data))OpenTuneLog("stderr: "+e.Data);};
   process.Exited+=(_,_)=>{
    Dispatcher.BeginInvoke(new Action(()=>{
     if(ReferenceEquals(openTuneProcess,process)){
      SignatureObserveEngineExit();SignatureCancelOnlineLookup();signatureOnlineObserved=null;openTuneProcess=null;openTuneInput=null;openTuneReady=false;openTuneActive=false;playing=false;if(fullRestoring&&fullSession?.Provider=="online")FullResumeFailed("Motore musicale terminato durante il ripristino. Premi Play per riprovare.");
      OpenTuneLog("process exited: "+process.ExitCode);
      if(ready)Send(new{type="openTuneDisconnected",message="Motore musicale terminato. Riapri Music Hub per riavviarlo."});
     }
    }));
   };
   if(!process.Start())throw new InvalidOperationException("Impossibile avviare il motore OpenTune.");
   openTuneHistoryRequested=false;
   openTuneProcess=process;
   openTuneInput=process.StandardInput;
   openTuneInput.AutoFlush=true;
   process.BeginOutputReadLine();
   process.BeginErrorReadLine();
   OpenTuneLog("started pid="+process.Id);
  }
 }

 async Task OpenTuneProxyArtwork(string image, string artworkKey) {
  try {
   if (!Uri.TryCreate(image,UriKind.Absolute,out var uri)||uri.Scheme!=Uri.UriSchemeHttps) return;
   if (!(uri.Host.EndsWith(".googleusercontent.com",StringComparison.OrdinalIgnoreCase)||uri.Host.EndsWith(".ggpht.com",StringComparison.OrdinalIgnoreCase)||uri.Host.EndsWith(".ytimg.com",StringComparison.OrdinalIgnoreCase))) return;
   string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(image)));
   Directory.CreateDirectory(OpenTuneArtworkDir);
   string? file=Directory.GetFiles(OpenTuneArtworkDir,hash+".*").FirstOrDefault(x=>x.EndsWith(".jpg")||x.EndsWith(".png")||x.EndsWith(".webp"));
   if(file==null){
    using var timeout=new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(15));
    using var response=await http.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
    response.EnsureSuccessStatusCode();
    string ext=response.Content.Headers.ContentType?.MediaType switch {"image/jpeg"=>".jpg","image/png"=>".png","image/webp"=>".webp",_=>""};
    if(ext==""||response.Content.Headers.ContentLength>2_000_000)return;
    using var input=await response.Content.ReadAsStreamAsync(timeout.Token);
    using var output=new MemoryStream(); byte[] buffer=new byte[16384]; int n;
    while((n=await input.ReadAsync(buffer.AsMemory(),timeout.Token))>0){if(output.Length+n>2_000_000)return;output.Write(buffer,0,n);}
    if(output.Length==0)return;
    file=Path.Combine(OpenTuneArtworkDir,hash+ext);
    File.WriteAllBytes(file,output.ToArray());
   }
   File.SetLastWriteTimeUtc(file,DateTime.UtcNow);
   foreach(var stale in new DirectoryInfo(OpenTuneArtworkDir).GetFiles().OrderByDescending(x=>x.LastWriteTimeUtc).Skip(96)){try{stale.Delete();}catch{}}
   string url="https://artwork.wolf.local/"+Path.GetFileName(file);
   await Dispatcher.InvokeAsync(()=>{if(openTuneArtworkKey==artworkKey){openTuneCachedArt=url;UpdateOpenTuneHistoryArtwork(openTuneTrackId,file);}});
  }catch(Exception ex){OpenTuneLog("artwork proxy: "+ex.Message);}
 }

 void OpenTuneReceive(string line) {
  try {
   using var doc=JsonDocument.Parse(line);
   var root=doc.RootElement;
   string type=root.TryGetProperty("type",out var t)?t.GetString()??"":"";
   if(type=="ready")openTuneReady=true;
   string title="",artist="",album="",image="",id="";
   string playerError=type=="openTunePlayer"?FS(root,"error"):"",playerId=type=="openTunePlayer"?FS(root,"id"):"";
   bool isPlaying=false,hasMedia=false;
   double volume=-1;
   if(type=="media"){
    hasMedia=true;
    title=root.TryGetProperty("title",out var ti)?ti.GetString()??"":"";
    artist=root.TryGetProperty("artist",out var ar)?ar.GetString()??"":"";
    album=root.TryGetProperty("album",out var al)?al.GetString()??"":"";
    image=root.TryGetProperty("art",out var im)?im.GetString()??"":"";
    id=root.TryGetProperty("id",out var trackId)?trackId.GetString()??"":"";
    isPlaying=root.TryGetProperty("playing",out var pl)&&pl.GetBoolean();
   }
   if(type=="openTunePlayer"&&root.TryGetProperty("volume",out var v)&&v.ValueKind==JsonValueKind.Number)volume=v.GetDouble();
   string lyricId=type=="lyricsResult"&&root.TryGetProperty("id",out var li)?li.GetString()??"":"";
   string lyricText=type=="lyricsResult"&&root.TryGetProperty("text",out var lt)?lt.GetString()??"":"";
   Dispatcher.BeginInvoke(new Action(()=>{
    if(type=="ready")openTuneReady=true;
    if(type=="lyricsResult"&&lyricId==openTuneTrackId&&!string.IsNullOrWhiteSpace(lyricText)&&(!openTuneLyrics.Contains("[")||lyricText.Contains("[")))openTuneLyrics=lyricText;
    if(type=="historyResult"&&!signatureSuppressProviderHistory){MergeOpenTuneHistory(line);}
    if(hasMedia){
     // An idle engine does not own the desktop transport. Never alternate two empty providers.
     if(string.IsNullOrWhiteSpace(id)){
      if(openTuneActive){openTuneActive=false;DisableInternalMedia();openTuneTrackId="";openTuneArtworkKey="";openTuneCachedArt="";openTuneLyrics="";key="";art="";lyrics="";playing=false;lastRecorded="";AlphaPlayback(false,"","");}
      return;
     }
     bool changed=!openTuneActive||openTuneTrackId!=id;
     string mediaKey=artist+" | "+title;
     if(changed){openTuneLyrics="";lyrics="";openTuneCachedArt="";openTuneArtworkKey="";openTuneOriginalArt="";key=mediaKey;_=Lyrics(artist,title,mediaKey);}if(string.IsNullOrWhiteSpace(image))image=openTuneOriginalArt;else openTuneOriginalArt=image;
     key=mediaKey;playing=isPlaying;openTuneActive=true;openTuneTrackId=id;SignatureRecoveryMedia(id,isPlaying);PublishInternalMedia(title,artist,album,isPlaying);
     string artworkKey=id+"|"+image;
     if(openTuneArtworkKey!=artworkKey){openTuneArtworkKey=artworkKey;openTuneCachedArt="";if(image.StartsWith("https://",StringComparison.OrdinalIgnoreCase))_=OpenTuneProxyArtwork(image,artworkKey);}
     string displayArt=string.IsNullOrEmpty(openTuneCachedArt)?image:openTuneCachedArt;
     bool artChanged=art!=displayArt;art=displayArt;
     AlphaPlayback(isPlaying,title,artist);
     if(changed||artChanged)LiveSend(new{type="media",art,title,artist,playing=isPlaying});
     if(isPlaying&&historyEnabled)RecordHistory(title,artist,album,"OpenTune / YouTube Music",id,image);
     var obj=JsonNode.Parse(line)!.AsObject();obj["provider"]="opentune";obj["art"]=displayArt;obj["lyrics"]=string.IsNullOrWhiteSpace(openTuneLyrics)?lyrics:openTuneLyrics;
     SendRaw(obj.ToJsonString());return;
    }
    if(type=="searchResult"||type=="openTunePlayer"){using var stateDoc=JsonDocument.Parse(line);if(type=="searchResult")SignatureOnlineSearchResult(stateDoc.RootElement);else SignatureObserveOnlineQueue(stateDoc.RootElement);}
    if(type=="openTunePlayer")SignatureObservePlayer(playerError,playerId);
    if(volume>=0)openTuneLastVolume=volume.ToString(System.Globalization.CultureInfo.InvariantCulture);
    SendRaw(line);
   }));
  } catch(Exception ex) {
   OpenTuneLog("invalid output: "+ex.Message+" :: "+line[..Math.Min(line.Length,300)]);
  }
 }

 void SendRaw(string json) {
  if(!ready||web.CoreWebView2==null)return;
  if(Dispatcher.CheckAccess())PostFullJson(json);
  else Dispatcher.BeginInvoke(new Action(()=>{if(ready)PostFullJson(json);}));
 }

 void OpenTuneWrite(string action,JsonElement? payload=null) {
  OpenTuneEnsureStarted();
  lock(openTuneGate) {
   if(openTuneInput==null)throw new InvalidOperationException("Il motore OpenTune non è pronto.");
   using var ms=new MemoryStream();
   using(var writer=new Utf8JsonWriter(ms)){
    writer.WriteStartObject();
    writer.WriteString("cmd",action);
    if(payload.HasValue&&payload.Value.ValueKind==JsonValueKind.Object){
     foreach(var p in payload.Value.EnumerateObject()){
      if(p.NameEquals("action")||p.NameEquals("cmd"))continue;
      p.WriteTo(writer);
     }
    }
    writer.WriteEndObject();
   }
   openTuneInput.WriteLine(Encoding.UTF8.GetString(ms.ToArray()));
   openTuneInput.Flush();
  }
 }

 async Task OpenTuneCommand(JsonElement r) {
  string action=r.TryGetProperty("action",out var a)?a.GetString()??"":"";
  if(action=="start"){OpenTuneEnsureStarted();OpenTuneWrite("ping");if(!openTuneHistoryRequested){openTuneHistoryRequested=true;LoadHistory();if(history.Any(x=>x.Source.StartsWith("OpenTune",StringComparison.OrdinalIgnoreCase)&&(x.ProviderId==""||x.Art=="")))OpenTuneWrite("history");}return;}
  if(action=="playPause"&&(fullAwaiting||fullRestoring)){await ResumeFullSession();return;}
  if(action=="stop"){OpenTuneStopPlayback();return;}
  if(action=="shutdown"){OpenTuneDispose();return;}
  if(action=="play"||action=="playMany"||action=="playCollection"){
   if(localTrack!=null)FusionStop();
   if(session!=null&&!IsInternalMediaSession(session)){try{if(session.GetPlaybackInfo().PlaybackStatus==Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)await session.TryPauseAsync();}catch(Exception ex){OpenTuneLog("pause external: "+ex.Message);}}
  }
  OpenTuneWrite(action,r);
 }

 async Task OpenTunePlayHistory(string id,string title,string artist) {
  using var doc=JsonDocument.Parse(JsonSerializer.Serialize(new{id,title,artist}));
  if(localTrack!=null)FusionStop();
  if(session!=null&&!IsInternalMediaSession(session)){try{if(session.GetPlaybackInfo().PlaybackStatus==Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)await session.TryPauseAsync();}catch(Exception ex){OpenTuneLog("pause external: "+ex.Message);}}
  OpenTuneWrite("playHistory",doc.RootElement);
 }

 void OpenTuneStopPlayback() {SignatureResetRecovery();SignatureCancelOnlineLookup();signatureOnlineObserved=null;
  try{if(openTuneProcess is {HasExited:false})OpenTuneWrite("stop");}catch(Exception ex){OpenTuneLog("stop: "+ex.Message);}
  openTuneActive=false;
 }

 void OpenTuneToggleTray() {
  try{if(fullAwaiting||fullRestoring){_=ResumeFullSession();return;}if(openTuneActive)OpenTuneWrite("playPause");else if(localTrack!=null)FusionToggle();else if(session!=null)_=session.TryTogglePlayPauseAsync();}catch(Exception ex){OpenTuneLog("tray play: "+ex.Message);}
 }

 void OpenTuneDispose() {SignatureResetRecovery();
  Process? process;
  lock(openTuneGate){process=openTuneProcess;}
  if(process==null)return;
  try {
   if(!process.HasExited){try{OpenTuneWrite("shutdown");}catch{}if(!process.WaitForExit(1800)){process.Kill(true);process.WaitForExit(1000);}}
  } catch(Exception ex){OpenTuneLog("dispose: "+ex.Message);}
  lock(openTuneGate){if(ReferenceEquals(openTuneProcess,process)){openTuneProcess=null;openTuneInput=null;openTuneReady=false;}}
  openTuneActive=false;
  try{process.Dispose();}catch{}
 }
}
