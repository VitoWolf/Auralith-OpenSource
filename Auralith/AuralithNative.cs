using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Runtime.InteropServices;
using System.IO;
using System.Text.Json;
using System.Diagnostics;
using NAudio.CoreAudioApi;
using Windows.Media;
using Windows.Media.Control;
partial class Wolf {
 Rect cinemaRestore=Rect.Empty;
 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
 void InitAuralithChrome(){
  Background=new SolidColorBrush(Color.FromRgb(10,12,22));
  var chrome=new WindowChrome{CaptionHeight=0,GlassFrameThickness=new Thickness(0),ResizeBorderThickness=new Thickness(8),CornerRadius=new CornerRadius(18),UseAeroCaptionButtons=false};
  WindowChrome.SetWindowChrome(this,chrome);
  void UpdateResizeInsets(){providerRoot.Margin=new Thickness(0);chrome.CornerRadius=new CornerRadius(WindowState==WindowState.Normal?18:0);SendFullResizeState();}
  StateChanged+=(_,_)=>UpdateResizeInsets();
  System.ComponentModel.DependencyPropertyDescriptor.FromProperty(ResizeModeProperty,typeof(Window)).AddValueChanged(this,(_,_)=>UpdateResizeInsets());UpdateResizeInsets();
  SourceInitialized+=(_,_)=>{try{var h=new WindowInteropHelper(this).Handle;int dark=1,none=unchecked((int)0xfffffffe),round=2;DwmSetWindowAttribute(h,20,ref dark,4);DwmSetWindowAttribute(h,34,ref none,4);DwmSetWindowAttribute(h,33,ref round,4);Icon=BitmapFrame.Create(new Uri(Path.Combine(AppContext.BaseDirectory,"ui","auralith.png")));}catch(Exception ex){Log("window chrome",ex);}};
 }
 [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out int value,int size);
 [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int left,int top,int right,int bottom);
 [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
 [DllImport("gdi32.dll")] static extern bool PtInRegion(IntPtr h,int x,int y);
 [DllImport("user32.dll")] static extern int GetWindowRgn(IntPtr hwnd,IntPtr region);
 // WebView2 owns a child HWND covering the entire client area. Its invisible
 // edge handles explicitly hand off to the Windows native sizing loop.
 bool FullResizeAllowed()=>WindowState==WindowState.Normal&&ResizeMode!=ResizeMode.NoResize&&ResizeMode!=ResizeMode.CanMinimize&&!cinema&&!islandActive;
 void SendFullResizeState(){if(ready)Send(new{type="fullResizeState",enabled=FullResizeAllowed()});}
 static int FullResizeDirection(string edge)=>edge switch{"left"=>1,"right"=>2,"top"=>3,"top-left"=>4,"top-right"=>5,"bottom"=>6,"bottom-left"=>7,"bottom-right"=>8,_=>0};
 [DllImport("user32.dll",EntryPoint="GetAsyncKeyState")] static extern short FullResizeKeyState(int key);
 void BeginFullResize(string edge){
  int direction=FullResizeDirection(edge);
  if(direction==0||!FullResizeAllowed()||(FullResizeKeyState(1)&0x8000)==0)return;
  var hwnd=new WindowInteropHelper(this).Handle;if(hwnd==IntPtr.Zero)return;
  var pos=System.Windows.Forms.Cursor.Position;
  var packed=new IntPtr(unchecked((pos.X&0xffff)|((pos.Y&0xffff)<<16)));
  ReleaseCapture();
  PostMessage(hwnd,0x0112,new IntPtr(0xF000+direction),packed);
 }
 void VerifyFullResize(){
  string[] edges={"left","right","top","top-left","top-right","bottom","bottom-left","bottom-right"};
  if(!FullResizeAllowed()||edges.Where((e,i)=>FullResizeDirection(e)!=i+1).Any()||FullResizeDirection("invalid")!=0||providerRoot.Margin!=new Thickness(0))throw new InvalidOperationException("Native resize routing failed");
 }
 void VerifyFullChrome(){
  var chrome=WindowChrome.GetWindowChrome(this);
  if(providerRoot.Margin!=new Thickness(0)||chrome==null||chrome.CornerRadius.TopLeft<16||chrome.ResizeBorderThickness.Left<5)throw new InvalidOperationException("Borderless rounded window contract failed");
  var h=new WindowInteropHelper(this).Handle;var region=CreateRectRgn(0,0,0,0);
  bool nativeRounded=false;try{if(region!=IntPtr.Zero&&GetWindowRgn(h,region)>1)nativeRounded=!PtInRegion(region,0,0)&&PtInRegion(region,30,30);}finally{if(region!=IntPtr.Zero)DeleteObject(region);}
  bool dwmRounded=DwmGetWindowAttribute(h,33,out int corner,4)==0&&corner==2;
  if(!nativeRounded&&!dwmRounded)throw new InvalidOperationException("Windows did not apply rounded corners");
 }
 System.Drawing.Icon LoadTrayIcon(){try{return new System.Drawing.Icon(Path.Combine(AppContext.BaseDirectory,"ui","auralith.ico"));}catch{return System.Drawing.SystemIcons.Application;}}
 sealed class HistoryEntry {public HistoryEntry(){}public string Id{get;set;}="";public string Title{get;set;}="";public string Artist{get;set;}="";public string Album{get;set;}="";public string Source{get;set;}="";public string Art{get;set;}="";public string ProviderId{get;set;}="";public string Url{get;set;}="";public DateTime At{get;set;}public int Count{get;set;}=1;}
 readonly List<HistoryEntry> history=new(); string lastRecorded=""; bool historyLoaded; string HistoryFile=>Path.Combine(dir,"history-auralith.json");
 static string TrackId(string title,string artist)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes((artist.Trim()+"|"+title.Trim()).ToLowerInvariant())))[..24];
 void LoadHistory(){if(historyLoaded)return;historyLoaded=true;try{if(File.Exists(HistoryFile)){history.AddRange((JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(HistoryFile))??new()).Take(180));}else{var old=Path.Combine(dir,"history.txt");if(File.Exists(old))foreach(var line in File.ReadLines(old).TakeLast(500).Reverse()){int split=line.IndexOf("  ",StringComparison.Ordinal);if(split<0)continue;string[] parts=line[(split+2)..].Split(" | ",2,StringSplitOptions.None);if(parts.Length!=2)continue;var id=TrackId(parts[1],parts[0]);if(history.Any(x=>x.Id==id))continue;DateTime.TryParse(line[..split],out var date);history.Add(new(){Id=id,Title=parts[1],Artist=parts[0],At=date});if(history.Count==180)break;}SaveHistory();}}catch(Exception ex){Log("history load",ex);}}
 void SaveHistory(){try{Directory.CreateDirectory(dir);var temp=HistoryFile+".tmp";File.WriteAllText(temp,JsonSerializer.Serialize(history));File.Move(temp,HistoryFile,true);}catch(Exception ex){Log("history save",ex);}}
 string Thumb(string data){if(string.IsNullOrEmpty(data))return "";if(Uri.TryCreate(data,UriKind.Absolute,out var uri)&&uri.Scheme=="https")return data;try{using var ms=new MemoryStream(Convert.FromBase64String(data[(data.IndexOf(',')+1)..]));var img=new BitmapImage();img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.DecodePixelWidth=256;img.StreamSource=ms;img.EndInit();var enc=new JpegBitmapEncoder{QualityLevel=83};enc.Frames.Add(BitmapFrame.Create(img));using var outp=new MemoryStream();enc.Save(outp);return "data:image/jpeg;base64,"+Convert.ToBase64String(outp.ToArray());}catch(Exception ex){Log("history art",ex);return "";}}
 void RecordHistory(string title,string artist,string album,string source,string providerId="",string? cover=null){
  if(string.IsNullOrWhiteSpace(title))return;LoadHistory();string id=TrackId(title,artist);string image=cover??art;
  var existing=history.FirstOrDefault(x=>x.Id==id);
  if(id==lastRecorded&&existing!=null){bool updated=false;if(existing.Art==""&&image!=""){existing.Art=Thumb(image);updated=existing.Art!="";}if(providerId!=""&&existing.ProviderId!=providerId){existing.ProviderId=providerId;updated=true;}if(updated){SaveHistory();SendHistory();}return;}
  lastRecorded=id;var h=existing??new HistoryEntry{Id=id,Count=0};history.Remove(h);h.Title=title;h.Artist=artist;h.Album=album;h.Source=source;h.At=DateTime.Now;h.Count++;if(providerId!="")h.ProviderId=providerId;if(image!=""&&(!h.Art.StartsWith("data:image/")||!image.StartsWith("https://",StringComparison.OrdinalIgnoreCase))){var thumb=Thumb(image);if(thumb!="")h.Art=thumb;}history.Insert(0,h);if(history.Count>180)history.RemoveRange(180,history.Count-180);SaveHistory();SendHistory();
 }
 void UpdateOpenTuneHistoryArtwork(string id,string file){
  if(!historyEnabled||id=="")return;
  try{LoadHistory();var entry=history.FirstOrDefault(x=>x.ProviderId==id);if(entry==null||entry.Art.StartsWith("data:image/"))return;string data="data:image/jpeg;base64,"+Convert.ToBase64String(File.ReadAllBytes(file));string thumb=Thumb(data);if(thumb!=""){entry.Art=thumb;SaveHistory();SendHistory();}}catch(Exception ex){Log("OpenTune history artwork",ex);}
 }
 void MergeOpenTuneHistory(string json){
  try{LoadHistory();using var doc=JsonDocument.Parse(json);if(!doc.RootElement.TryGetProperty("items",out var items))return;bool updated=false;
   foreach(var item in items.EnumerateArray()){
    string title=item.GetProperty("title").GetString()??"",artist=item.GetProperty("artist").GetString()??"";
    var entry=history.FirstOrDefault(x=>x.Id==TrackId(title,artist)&&x.Source.StartsWith("OpenTune",StringComparison.OrdinalIgnoreCase));if(entry==null)continue;
    string id=item.GetProperty("id").GetString()??"",image=item.GetProperty("art").GetString()??"";
    if(id!=""&&entry.ProviderId!=id){entry.ProviderId=id;updated=true;}
    if(entry.Art==""&&image!=""){entry.Art=Thumb(image);updated|=entry.Art!="";}
   }if(updated){SaveHistory();SendHistory();}
  }catch(Exception ex){Log("OpenTune history migration",ex);}
 }
 void SendHistory(){LoadHistory();Send(new{type="historyGrid",items=history.Select(x=>new{id=x.Id,title=x.Title,artist=x.Artist,album=x.Album,source=x.Source,art=x.Art,url=x.Url,at=x.At,count=x.Count})});}
 void ClearHistory(){history.Clear();lastRecorded=key.Length==0?"":lastRecorded;File.Delete(Path.Combine(dir,"history.txt"));SaveHistory();SendHistory();}
 void RemoveHistory(string id){history.RemoveAll(x=>x.Id==id);SaveHistory();SendHistory();}
 bool IsMusicLink(string url){if(!Uri.TryCreate(url,UriKind.Absolute,out var u))return false;if(u.Scheme=="spotify")return System.Text.RegularExpressions.Regex.IsMatch(url,@"^spotify:track:[A-Za-z0-9]{22}$");return u.Scheme=="https"&&u.IsDefaultPort&&string.IsNullOrEmpty(u.UserInfo)&&new[]{"open.spotify.com","music.apple.com","music.youtube.com","www.youtube.com","youtu.be","www.deezer.com","soundcloud.com","tidal.com","listen.tidal.com"}.Contains(u.Host,StringComparer.OrdinalIgnoreCase);}
 void LinkHistory(string id,string url){var entry=history.FirstOrDefault(x=>x.Id==id);if(entry==null)return;url=url.Trim();if(url!=""&&!IsMusicLink(url))throw new InvalidOperationException("Inserisci un link HTTPS di un servizio musicale supportato oppure un URI spotify:track.");entry.Url=url;SaveHistory();SendHistory();Notice(url==""?"Link rimosso.":"Collegamento salvato.");}
 async Task ReplayHistory(string id){var h=history.FirstOrDefault(x=>x.Id==id);if(h==null)return;if(h.Source.StartsWith("OpenTune",StringComparison.OrdinalIgnoreCase)){await OpenTunePlayHistory(h.ProviderId,h.Title,h.Artist);return;}if(h.Source=="Auralith Local"){FusionLoad();var local=fusionState.tracks.FirstOrDefault(x=>x.title==h.Title&&x.artist==h.Artist&&(File.Exists(x.path)||FusionHasOffline(x)));if(local!=null){await FusionReplaceQueue(new(){local.id});return;}}if(session!=null){try{var m=await session.TryGetMediaPropertiesAsync();if(TrackId(m.Title,m.Artist)==id){bool seek=await session.TryChangePlaybackPositionAsync(0);bool play=await session.TryPlayAsync();if(seek&&play){Notice("Brano riavviato.");return;}}}catch(Exception ex){Log("history replay",ex);}}using(var search=JsonDocument.Parse(JsonSerializer.Serialize(new{query=h.Title+" "+h.Artist})))OpenTuneWrite("search",search.RootElement);}
 // Windows media sessions do not expose volume. Match the recognized application process to Core Audio.
 bool MatchesProcess(string source,uint pid){if(pid==0)return false;try{using var p=Process.GetProcessById((int)pid);string n=p.ProcessName.ToLowerInvariant(),s=source.ToLowerInvariant();return (s.Contains("spotify")&&n=="spotify")||(s.Contains("applemusic")&&n.Contains("applemusic"))||(s.Contains("itunes")&&n=="itunes")||(s.Contains("chrome")&&n=="chrome")||(s.Contains("msedge")&&n=="msedge")||(s.Contains("firefox")&&n=="firefox")||(s.Contains("vlc")&&n=="vlc")||(s.Contains("foobar2000")&&n=="foobar2000");}catch{return false;}}
 void TryPlayerAudio(){try{if(openTuneActive){Send(new{type="playerAudio",available=true,value=double.TryParse(openTuneLastVolume,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var ov)?ov:.8,muted=openTuneLastVolume=="0",scope="Auralith / OpenTune"});return;}if(localTrack!=null)FusionVolume();else PlayerAudio();}catch(Exception ex){Log("player audio",ex);Send(new{type="playerAudio",available=false});}}
 void PlayerAudio(double? value=null,bool? muted=null){using var en=new MMDeviceEnumerator();using var dev=en.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);string source=session?.SourceAppUserModelId??"";var sessions=dev.AudioSessionManager.Sessions;var matches=new List<AudioSessionControl>();for(int i=0;i<sessions.Count;i++){var a=sessions[i];try{if(MatchesProcess(source,a.GetProcessID)&&a.SimpleAudioVolume!=null)matches.Add(a);else a.Dispose();}catch{a.Dispose();}}try{if(matches.Count>0){foreach(var a in matches){if(value.HasValue)a.SimpleAudioVolume.Volume=(float)Math.Clamp(value.Value,0,1);if(muted.HasValue)a.SimpleAudioVolume.Mute=muted.Value;}Send(new{type="playerAudio",available=true,value=matches[0].SimpleAudioVolume.Volume,muted=matches.All(a=>a.SimpleAudioVolume.Mute),scope="Volume app (tutte le sessioni)"});}else{if(value.HasValue)dev.AudioEndpointVolume.MasterVolumeLevelScalar=(float)Math.Clamp(value.Value,0,1);if(muted.HasValue)dev.AudioEndpointVolume.Mute=muted.Value;Send(new{type="playerAudio",available=true,value=dev.AudioEndpointVolume.MasterVolumeLevelScalar,muted=dev.AudioEndpointVolume.Mute,scope="Volume sistema"});}}finally{foreach(var a in matches)a.Dispose();}}
 DateTimeOffset? sleepUntil; string sleepSource="";
 void SendTransportState(GlobalSystemMediaTransportControlsSessionPlaybackInfo p){Send(new{type="transportState",shuffleEnabled=p.Controls.IsShuffleEnabled,shuffle=p.IsShuffleActive??false,repeatEnabled=p.Controls.IsRepeatEnabled,repeat=(int)(p.AutoRepeatMode??MediaPlaybackAutoRepeatMode.None)});}
 async Task ChangeShuffle(){if(session==null)return;var p=session.GetPlaybackInfo();if(!p.Controls.IsShuffleEnabled||!await session.TryChangeShuffleActiveAsync(!(p.IsShuffleActive??false)))Notice("Il player non consente il controllo Shuffle.");}
 async Task ChangeRepeat(){if(session==null)return;var p=session.GetPlaybackInfo();var next=(MediaPlaybackAutoRepeatMode)(((int)(p.AutoRepeatMode??MediaPlaybackAutoRepeatMode.None)+1)%3);if(!p.Controls.IsRepeatEnabled||!await session.TryChangeAutoRepeatModeAsync(next))Notice("Il player non consente il controllo Repeat.");}
 void SetSleepTimer(int minutes){if(openTuneActive){using var request=JsonDocument.Parse(JsonSerializer.Serialize(new{minutes}));OpenTuneWrite("sleep",request.RootElement);return;}if(minutes<=0){sleepUntil=null;sleepSource="";Send(new{type="sleepState",seconds=0});Notice("Timer disattivato.");return;}if(localTrack==null&&session==null){Notice("Avvia il player prima di impostare il timer.");return;}sleepSource=localTrack!=null?"Auralith Local":session!.SourceAppUserModelId;sleepUntil=DateTimeOffset.UtcNow.AddMinutes(Math.Clamp(minutes,1,180));Send(new{type="sleepState",seconds=(int)Math.Ceiling((sleepUntil.Value-DateTimeOffset.UtcNow).TotalSeconds)});Notice("Timer musicale attivato.");}
 async Task SleepTick(){if(openTuneActive)return;if(!sleepUntil.HasValue)return;int remaining=(int)Math.Max(0,Math.Ceiling((sleepUntil.Value-DateTimeOffset.UtcNow).TotalSeconds));Send(new{type="sleepState",seconds=remaining});if(remaining>0)return;sleepUntil=null;try{if(sleepSource=="Auralith Local"){sleepSource="";if(localOut?.PlaybackState==NAudio.Wave.PlaybackState.Playing)localOut.Pause();Notice("Timer locale terminato.");return;}var s=manager?.GetSessions().FirstOrDefault(x=>x.SourceAppUserModelId==sleepSource);sleepSource="";if(s==null){Notice("Timer terminato: player non disponibile.");return;}if(s.GetPlaybackInfo().PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing){bool ok=await s.TryPauseAsync();Notice(ok?"Timer terminato: musica in pausa.":"Timer terminato: il player non ha accettato la pausa.");}else Notice("Timer terminato.");}catch(Exception ex){Log("sleep timer",ex);Notice("Timer terminato: pausa non disponibile.");}}
}
