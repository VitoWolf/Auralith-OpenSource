using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.IO.Pipes;
using NAudio.CoreAudioApi;
partial class Wolf {
 [ComImport,Guid("F8679F50-850A-41CF-9C72-430F290290C8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IAlphaPolicy {
 [PreserveSig]int M0();[PreserveSig]int M1();[PreserveSig]int M2();[PreserveSig]int M3();[PreserveSig]int M4();[PreserveSig]int M5();[PreserveSig]int M6();[PreserveSig]int M7();[PreserveSig]int M8();[PreserveSig]int M9();
 [PreserveSig]int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)]string id,int role);
 }
 static void SetDefaultRender(string id){var type=Type.GetTypeFromCLSID(new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9"),true)!;object obj=Activator.CreateInstance(type)!;try{var api=(IAlphaPolicy)obj;Marshal.ThrowExceptionForHR(api.SetDefaultEndpoint(id,1));Marshal.ThrowExceptionForHR(api.SetDefaultEndpoint(id,0));}finally{Marshal.FinalReleaseComObject(obj);}}
 sealed record SessionRow(string id,string name,int volume,bool muted,double? peak);
 sealed record AlphaProfile(string endpoint,int volume,bool muted);
 sealed class DayStats {public double seconds{get;set;}public int starts{get;set;}public Dictionary<string,int> artists{get;set;}=new();public Dictionary<string,int> tracks{get;set;}=new();public Dictionary<string,int> genres{get;set;}=new();}
 Dictionary<string,DayStats> alphaDays=new();bool alphaLoaded;long alphaAt,alphaFlush;string alphaTrack="";bool alphaWasPlaying;
 Dictionary<string,AlphaProfile> alphaProfiles=new();
 string discordId="",discordTrack="",discordArtist="",discordSent="";bool discordPlaying,discordBusy;long discordAt;
 NamedPipeClientStream? discordPipe;
 long perfAt;Dictionary<int,TimeSpan> perfSamples=new();
 string AlphaStatsPath=>Path.Combine(dir,"alpha-listening.json");
 string AlphaProfilesPath=>Path.Combine(dir,"alpha-profiles.json");
 void AlphaLoad(){if(alphaLoaded)return;alphaLoaded=true;try{if(File.Exists(AlphaStatsPath))alphaDays=JsonSerializer.Deserialize<Dictionary<string,DayStats>>(File.ReadAllText(AlphaStatsPath))??new();}catch(Exception e){Log("alpha stats",e);}try{if(File.Exists(AlphaProfilesPath))alphaProfiles=JsonSerializer.Deserialize<Dictionary<string,AlphaProfile>>(File.ReadAllText(AlphaProfilesPath))??new();}catch(Exception e){Log("alpha profiles",e);}}
 static void AlphaSave<T>(string path,T data){string temp=path+".tmp";File.WriteAllText(temp,JsonSerializer.Serialize(data));File.Move(temp,path,true);}
 void AlphaPlayback(bool active,string title,string artist){AlphaLoad();long now=Environment.TickCount64;string day=DateTime.Now.ToString("yyyy-MM-dd");string track=artist+" | "+title;
 SignatureTimelineObserve(active,title,artist);
 if(historyEnabled){if(!alphaDays.TryGetValue(day,out var row)){row=new DayStats();alphaDays[day]=row;}if(active&&alphaWasPlaying&&track==alphaTrack&&alphaAt>0)row.seconds+=Math.Clamp((now-alphaAt)/1000d,0,2);if(active&&(!alphaWasPlaying||track!=alphaTrack)){row.starts++;row.artists??=new();row.tracks??=new();if(!string.IsNullOrWhiteSpace(artist)){row.artists[artist]=row.artists.GetValueOrDefault(artist)+1;}if(!string.IsNullOrWhiteSpace(title))row.tracks[track]=row.tracks.GetValueOrDefault(track)+1;if(localTrack!=null&&!openTuneActive&&!string.IsNullOrWhiteSpace(localTrack.genre)){row.genres??=new();row.genres[localTrack.genre]=row.genres.GetValueOrDefault(localTrack.genre)+1;}}if(now-alphaFlush>60000){alphaFlush=now;try{AlphaSave(AlphaStatsPath,alphaDays);}catch(Exception e){Log("alpha stats save",e);}}}
 alphaAt=now;alphaTrack=track;alphaWasPlaying=active;discordTrack=signaturePrivate?"":title;discordArtist=signaturePrivate?"":artist;discordPlaying=!signaturePrivate&&active;
 if(discordId!=""&&!discordBusy&&now-discordAt>15000){discordAt=now;_=DiscordUpdate();}
 }
 object AlphaReplay(){
  var now=DateTime.Today;string day=now.ToString("yyyy-MM-dd"),month=day[..7],year=day[..4],week=now.AddDays(-((int)now.DayOfWeek+6)%7).ToString("yyyy-MM-dd");
  var thisWeek=alphaDays.Where(x=>string.CompareOrdinal(x.Key,week)>=0&&string.CompareOrdinal(x.Key,day)<=0).Select(x=>x.Value).ToArray();
  var thisMonth=alphaDays.Where(x=>x.Key.StartsWith(month)).Select(x=>x.Value).ToArray();
  var thisYear=alphaDays.Where(x=>x.Key.StartsWith(year)).Select(x=>x.Value).ToArray();
  var artists=thisYear.SelectMany(x=>x.artists??new Dictionary<string,int>()).GroupBy(x=>x.Key).Select(g=>new{name=g.Key,count=g.Sum(x=>x.Value)}).OrderByDescending(x=>x.count).Take(20).ToArray();
  var tracks=thisYear.SelectMany(x=>x.tracks??new Dictionary<string,int>()).GroupBy(x=>x.Key).Select(g=>new{name=g.Key,count=g.Sum(x=>x.Value)}).OrderByDescending(x=>x.count).Take(20).ToArray();
  var genres=thisYear.SelectMany(x=>x.genres??new Dictionary<string,int>()).GroupBy(x=>x.Key).Select(g=>new{name=g.Key,count=g.Sum(x=>x.Value)}).OrderByDescending(x=>x.count).Take(20).ToArray();
  return new{today=alphaDays.GetValueOrDefault(day),weekSeconds=thisWeek.Sum(x=>x.seconds),weekStarts=thisWeek.Sum(x=>x.starts),monthSeconds=thisMonth.Sum(x=>x.seconds),monthStarts=thisMonth.Sum(x=>x.starts),yearSeconds=thisYear.Sum(x=>x.seconds),yearStarts=thisYear.Sum(x=>x.starts),artists,tracks,genres,days=alphaDays.Where(x=>x.Key.StartsWith(month)).OrderBy(x=>x.Key).ToDictionary(x=>x.Key,x=>x.Value)};
 }
 void AlphaClose(){SignatureTimelineFlush();if(alphaLoaded)try{AlphaSave(AlphaStatsPath,alphaDays);}catch{}try{discordPipe?.Dispose();}catch{}}
 static List<SessionRow> AlphaMixer(JsonElement r){
 using var en=new MMDeviceEnumerator();using var dev=en.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);var rows=new List<SessionRow>();var sessions=dev.AudioSessionManager.Sessions;
 string action=r.GetProperty("action").GetString()??"mixer";string requested=r.TryGetProperty("id",out var key)?key.GetString()??"":"";
 bool applied=false;for(int i=0;i<sessions.Count;i++){using var s=sessions[i];string id=s.GetSessionInstanceIdentifier;string name=s.DisplayName;if(string.IsNullOrWhiteSpace(name)){try{using var p=Process.GetProcessById((int)s.GetProcessID);name=p.ProcessName;}catch{name="Audio di sistema";}}
 if(id==requested){if(action=="sessionVolume"){s.SimpleAudioVolume.Volume=(float)Math.Clamp(r.GetProperty("value").GetDouble(),0,100)/100;applied=true;}if(action=="sessionMute"){s.SimpleAudioVolume.Mute=r.GetProperty("value").GetBoolean();applied=true;}}
 double? peak=null;try{peak=s.AudioMeterInformation.MasterPeakValue*100;}catch{}rows.Add(new SessionRow(id,name,(int)Math.Round(s.SimpleAudioVolume.Volume*100),s.SimpleAudioVolume.Mute,peak));}
 if(action!="mixer"&&!applied)throw new InvalidOperationException("Sessione audio non più presente.");
 return rows;
 }
 static object AlphaMixOutputs(){using var en=new MMDeviceEnumerator();var rows=new List<object>();foreach(var d in en.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active)){using(d)rows.Add(new{id=d.ID,name=d.FriendlyName});}return rows;}
 static object AlphaHostMix(JsonElement r){
 string game=r.GetProperty("game").GetString()??"",chat=r.GetProperty("chat").GetString()??"";int value=r.GetProperty("value").GetInt32();
 if(game==""||chat==""||game==chat||value<0||value>100)throw new InvalidOperationException("Scegli due uscite distinte e un valore valido");
 using var en=new MMDeviceEnumerator();var outputs=new HashSet<string>();foreach(var d in en.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active)){using(d)outputs.Add(d.ID);}
 if(!outputs.Contains(game)||!outputs.Contains(chat))throw new InvalidOperationException("Le uscite selezionate non sono più attive");
 using var g=en.GetDevice(game);using var c=en.GetDevice(chat);float oldG=g.AudioEndpointVolume.MasterVolumeLevelScalar,oldC=c.AudioEndpointVolume.MasterVolumeLevelScalar;
 float a=Math.Min(100,(100-value)*2)/100f,b=Math.Min(100,value*2)/100f;
 try{g.AudioEndpointVolume.MasterVolumeLevelScalar=a;c.AudioEndpointVolume.MasterVolumeLevelScalar=b;
 float actualG=g.AudioEndpointVolume.MasterVolumeLevelScalar,actualC=c.AudioEndpointVolume.MasterVolumeLevelScalar;
 if(Math.Abs(actualG-a)>.035||Math.Abs(actualC-b)>.035)throw new InvalidOperationException("Windows non ha confermato il bilanciamento");
 return new{gameVolume=(int)Math.Round(actualG*100),chatVolume=(int)Math.Round(actualC*100)};
 }catch{try{g.AudioEndpointVolume.MasterVolumeLevelScalar=oldG;c.AudioEndpointVolume.MasterVolumeLevelScalar=oldC;}catch{}throw;}
 }
 object AlphaPerformance(){var ids=new HashSet<int>{Environment.ProcessId};var roles=new Dictionary<int,string>{{Environment.ProcessId,"Auralith host"}};try{if(openTuneProcess is {HasExited:false}){ids.Add(openTuneProcess.Id);roles[openTuneProcess.Id]="OpenTune";AddEngineDescendants(openTuneProcess.Id,ids,roles);}}catch{}var views=new List<Microsoft.Web.WebView2.Wpf.WebView2>{web};views.AddRange(providerViews.Values);if(liveWeb!=null)views.Add(liveWeb);foreach(var view in views){try{var env=view.CoreWebView2?.Environment;if(env!=null)foreach(var p in env.GetProcessInfos()){ids.Add((int)p.ProcessId);roles[(int)p.ProcessId]="WebView2 "+p.Kind.ToString();}}catch{}}
 long now=Environment.TickCount64,ram=0,privateBytes=0,mainRam=0;double cpuDelta=0;var next=new Dictionary<int,TimeSpan>();var details=new List<object>();foreach(int id in ids){try{using var p=Process.GetProcessById(id);p.Refresh();ram+=p.WorkingSet64;privateBytes+=p.PrivateMemorySize64;details.Add(new{pid=id,name=roles.GetValueOrDefault(id,p.ProcessName),workingMB=Math.Round(p.WorkingSet64/1048576d,1),privateMB=Math.Round(p.PrivateMemorySize64/1048576d,1)});if(id==Environment.ProcessId)mainRam=p.WorkingSet64;var cpu=p.TotalProcessorTime;if(perfSamples.TryGetValue(id,out var before)&&cpu>=before)cpuDelta+=(cpu-before).TotalMilliseconds;next[id]=cpu;}catch{}}
 double? percent=perfAt>0&&now>perfAt?Math.Clamp(cpuDelta/(now-perfAt)/Environment.ProcessorCount*100,0,100):null;perfAt=now;perfSamples=next;return new{ramMB=Math.Round(ram/1048576d,1),mainMB=Math.Round(mainRam/1048576d,1),privateMB=Math.Round(privateBytes/1048576d,1),cpu=percent,processes=next.Count,details};}
 async Task AlphaStudioCommand(JsonElement r){string action=r.GetProperty("action").GetString()??"";int request=r.GetProperty("request").GetInt32();try{AlphaLoad();object result;
 switch(action){
 case "mixer":case "sessionVolume":case "sessionMute":result=new{sessions=await Task.Run(()=>AlphaMixer(r))};break;
 case "chatmixOutputs":result=new{outputs=await Task.Run(AlphaMixOutputs)};break;
 case "hostMix":result=await Task.Run(()=>AlphaHostMix(r));break;
 case "profiles":result=new{profiles=alphaProfiles};break;
 case "saveProfile":case "applyProfile":
 string name=r.GetProperty("name").GetString()??"";if(!new[]{"Gaming","Musica","Cinema"}.Contains(name))throw new InvalidOperationException("Profilo non valido");using(var en=new MMDeviceEnumerator()){if(action=="saveProfile"){using var d=en.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);alphaProfiles[name]=new AlphaProfile(d.ID,(int)Math.Round(d.AudioEndpointVolume.MasterVolumeLevelScalar*100),d.AudioEndpointVolume.Mute);AlphaSave(AlphaProfilesPath,alphaProfiles);}else{if(!alphaProfiles.TryGetValue(name,out var profile))throw new InvalidOperationException("Salva prima il profilo");using var d=en.GetDevice(profile.endpoint);if(d.State!=DeviceState.Active)throw new InvalidOperationException("Uscita non disponibile");SetDefaultRender(profile.endpoint);d.AudioEndpointVolume.MasterVolumeLevelScalar=profile.volume/100f;d.AudioEndpointVolume.Mute=profile.muted;using var confirmed=en.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);if(confirmed.ID!=profile.endpoint)throw new InvalidOperationException("Uscita non confermata");}}
 result=new{profiles=alphaProfiles,message=action=="saveProfile"?"Profilo salvato":"Profilo applicato"};break;
 case "stats":result=AlphaReplay();break;
 case "performance":result=AlphaPerformance();break;
 case "discord":string id=r.GetProperty("clientId").GetString()??"";if(id!=""&&!System.Text.RegularExpressions.Regex.IsMatch(id,@"^\d{17,20}$"))throw new InvalidOperationException("Application ID Discord non valido");if(discordBusy)throw new InvalidOperationException("Discord occupato. Riprova.");discordId=id;discordSent="";discordPipe?.Dispose();discordPipe=null;if(id!="")await DiscordUpdate();result=new{discordEnabled=id!="",message=id==""?"Discord disattivato":"Rich Presence configurata; verifica il client Discord"};break;
 default:throw new InvalidOperationException("Comando Alpha non supportato");}
 Send(new{type="alphaStudio",request,action,result});}catch(Exception ex){Send(new{type="alphaStudio",request,action,error=ex.Message});}}
 static async Task DiscordWrite(NamedPipeClientStream pipe,int opcode,object data,CancellationToken ct){var body=JsonSerializer.SerializeToUtf8Bytes(data);var header=new byte[8];System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(header,opcode);System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4),body.Length);await pipe.WriteAsync(header,ct);await pipe.WriteAsync(body,ct);await pipe.FlushAsync(ct);}
 static async Task<JsonDocument> DiscordRead(NamedPipeClientStream pipe,CancellationToken ct){byte[] h=new byte[8];await pipe.ReadExactlyAsync(h,ct);int len=System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(h.AsSpan(4));if(len<2||len>262144)throw new InvalidOperationException("Risposta Discord non valida");var data=new byte[len];await pipe.ReadExactlyAsync(data,ct);return JsonDocument.Parse(data);}
 async Task DiscordUpdate(){if(discordBusy||discordId=="")return;discordBusy=true;try{using var ct=new CancellationTokenSource(TimeSpan.FromSeconds(5));if(discordPipe==null||!discordPipe.IsConnected){discordPipe?.Dispose();discordPipe=null;for(int i=0;i<10;i++){var p=new NamedPipeClientStream(".","discord-ipc-"+i,PipeDirection.InOut,PipeOptions.Asynchronous);try{await p.ConnectAsync(150,ct.Token);discordPipe=p;break;}catch{p.Dispose();}}if(discordPipe==null)throw new InvalidOperationException("Discord desktop non in esecuzione");await DiscordWrite(discordPipe,0,new{v=1,client_id=discordId},ct.Token);using var hello=await DiscordRead(discordPipe,ct.Token);if(!hello.RootElement.TryGetProperty("evt",out var evt)||evt.GetString()!="READY")throw new InvalidOperationException("Handshake Discord non confermato");discordSent="";}string stamp=discordPlaying?discordTrack+"|"+discordArtist:"paused";if(stamp==discordSent)return;object? activity=discordPlaying?new{type=2,details=discordTrack.Length>120?discordTrack[..120]:discordTrack,state=discordArtist.Length>120?discordArtist[..120]:discordArtist}:null;string nonce=Guid.NewGuid().ToString("N");await DiscordWrite(discordPipe,1,new{cmd="SET_ACTIVITY",args=new{pid=Environment.ProcessId,activity},nonce},ct.Token);using var response=await DiscordRead(discordPipe,ct.Token);if(!response.RootElement.TryGetProperty("nonce",out var n)||n.GetString()!=nonce||(response.RootElement.TryGetProperty("evt",out var e)&&e.GetString()=="ERROR"))throw new InvalidOperationException("Discord non ha confermato la presenza");discordSent=stamp;Send(new{type="discordStatus",message="Discord: presenza confermata"});}catch(Exception ex){discordPipe?.Dispose();discordPipe=null;discordSent="";Send(new{type="discordStatus",message=ex.Message});}finally{discordBusy=false;}}
}
