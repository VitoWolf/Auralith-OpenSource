using System.IO;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using System.Windows;
using Microsoft.Win32;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NAudio.Dsp;
using NAudio.CoreAudioApi;

partial class Wolf {
 sealed record SignatureQueueUndo(string[] Before,string[] After,int BeforeIndex,int AfterIndex,string Active,long Until);
 SignatureQueueUndo? signatureQueueUndo;
 static bool SignatureUndoMatches(SignatureQueueUndo? u,long now,string active,int index,IEnumerable<string> queue,IEnumerable<string> known){if(u==null||now>u.Until||u.Active!=active||u.AfterIndex!=index||!queue.SequenceEqual(u.After))return false;var ids=known.ToHashSet();return u.Before.All(ids.Contains);}
 bool SignatureCanUndo()=>SignatureUndoMatches(signatureQueueUndo,Environment.TickCount64,localTrack?.id??"",fusionIndex,fusionState.queue,fusionState.tracks.Select(t=>t.id));
 static void VerifySignatureQueueUndo(){var u=new SignatureQueueUndo(new[]{"a","b","c"},new[]{"a","c"},1,0,"a",100);string[] after={"a","c"},known={"a","b","c"};if(!SignatureUndoMatches(u,99,"a",0,after,known)||SignatureUndoMatches(u,101,"a",0,after,known)||SignatureUndoMatches(u,99,"b",0,after,known)||SignatureUndoMatches(u,99,"a",1,after,known)||SignatureUndoMatches(u,99,"a",0,new[]{"c","a"},known)||SignatureUndoMatches(u,99,"a",0,after,after))throw new InvalidOperationException("Queue undo guard failed");}
 void SignatureRememberQueue(string[] before,int index){signatureQueueUndo=before.SequenceEqual(fusionState.queue)?null:new SignatureQueueUndo(before,fusionState.queue.ToArray(),index,fusionIndex,localTrack?.id??"",Environment.TickCount64+60000);}
 void SignatureUndoQueue(){if(!SignatureCanUndo()||signatureQueueUndo is not {} u)throw new InvalidOperationException("La coda è cambiata o il ripristino è scaduto");fusionState.queue=u.Before.ToList();fusionIndex=u.BeforeIndex;signatureQueueUndo=null;}
 sealed record FusionTrack(string id,string path,string title,string artist,string album,string genre,int year,int track,double duration,int sampleRate,int bitrate);
 sealed record FusionLevel(double rms,double peak,double gainDb);
 sealed record FusionParametric(float hz,float gain,float q);
 sealed class FusionDspSettings {
  public List<FusionParametric> filters{get;set;}=new();
  public float preamp{get;set;}
  public bool compressor{get;set;}
  public float threshold{get;set;}=-18;
  public float ratio{get;set;}=3;
  public bool limiter{get;set;}
  public float ceiling{get;set;}=-1;
 }
 sealed class FusionData {
  public List<FusionTrack> tracks{get;set;}=new();
  public List<string> queue{get;set;}=new();
  public Dictionary<string,List<string>> playlists{get;set;}=new();
  public HashSet<string> favorites{get;set;}=new();
  public Dictionary<string,int> plays{get;set;}=new();
  public Dictionary<string,int> ratings{get;set;}=new();
  public float[] eq{get;set;}=new float[10];
  public bool eqEnabled{get;set;}
  public bool shuffle{get;set;}
  public int repeat{get;set;}
  public double volume{get;set;}=.8;
  public bool muted{get;set;}
  public double speed{get;set;}=1;
  public int pitch{get;set;}
  public bool normalize{get;set;}
  public bool adaptiveEq{get;set;}
  public bool autoAnalyze{get;set;}
  public int volumeCap{get;set;}=100;
  public FusionDspSettings dsp{get;set;}=new();
  public bool exclusive{get;set;}
  public int crossfadeSeconds{get;set;}
  public bool gapless{get;set;}
  public Dictionary<string,FusionLevel> levels{get;set;}=new();
  public Dictionary<string,DateTimeOffset> added{get;set;}=new();
 }
 static readonly HashSet<string> FusionExtensions=new(StringComparer.OrdinalIgnoreCase){".mp3",".wav",".flac",".m4a",".aac",".alac",".aif",".aiff",".wma",".mp4",".ogg",".opus"};
 static readonly float[] FusionHz={31,62,125,250,500,1000,2000,4000,8000,16000};
 FusionData fusionState=new();bool fusionLoaded,fusionBusy;readonly HashSet<string> fusionMissing=new();
 FusionTrack? localTrack;AudioFileReader? localReader;IWavePlayer? localOut;FusionEq? localEq;int localGeneration;int fusionIndex=-1;IWavePlayer? fadingOutput;AudioFileReader? fadingReader;int fadeToken;float localFade=1,oldFade=0;bool fusionTransitioning;string localArt="";
 string FusionPath=>Path.Combine(dir,"fusion-library.json");
 void FusionLoad(){if(fusionLoaded)return;fusionLoaded=true;try{if(File.Exists(FusionPath)){var file=new FileInfo(FusionPath);if(file.Length>30_000_000)throw new InvalidOperationException("Libreria troppo grande");fusionState=JsonSerializer.Deserialize<FusionData>(File.ReadAllText(FusionPath))??new();if(fusionState.eq.Length!=10||fusionState.eq.Any(x=>!float.IsFinite(x)||Math.Abs(x)>12))fusionState.eq=new float[10];fusionState.volumeCap=Math.Clamp(fusionState.volumeCap,0,100);fusionState.volume=SignatureClampVolume(fusionState.volume,fusionState.volumeCap);fusionState.repeat=Math.Clamp(fusionState.repeat,0,2);fusionState.speed=double.IsFinite(fusionState.speed)?Math.Clamp(fusionState.speed,.75,1.5):1;fusionState.pitch=Math.Clamp(fusionState.pitch,-5,5);fusionState.levels??=new();fusionState.added??=new();fusionState.dsp??=new();if(!FusionValidDsp(fusionState.dsp))fusionState.dsp=new();fusionState.crossfadeSeconds=Math.Clamp(fusionState.crossfadeSeconds,0,10);}}catch(Exception ex){Log("fusion load",ex);fusionState=new();}}
 void FusionSave(){AlphaSave(FusionPath,fusionState);}
 string FusionCacheDir=>Path.Combine(dir,"FusionOffline");
 string FusionCachePath(FusionTrack t){string ext=Path.GetExtension(t.path).ToLowerInvariant();if(!System.Text.RegularExpressions.Regex.IsMatch(t.id,@"^[A-F0-9]{64}$")||!FusionExtensions.Contains(ext))throw new InvalidOperationException("Identificativo cache non valido");return Path.Combine(FusionCacheDir,t.id+ext);}
 bool FusionHasOffline(FusionTrack t){try{return File.Exists(FusionCachePath(t));}catch{return false;}}
 string FusionResolve(FusionTrack t){if(FusionHasOffline(t))return FusionCachePath(t);if(File.Exists(t.path))return t.path;throw new InvalidOperationException("Il file originale non è disponibile e non esiste una copia offline");}
 long FusionOfflineBytes(){try{return Directory.Exists(FusionCacheDir)?Directory.EnumerateFiles(FusionCacheDir).Where(x=>FusionExtensions.Contains(Path.GetExtension(x))).Sum(x=>new FileInfo(x).Length):0;}catch{return 0;}}
 void FusionRemoveCache(FusionTrack t){string p=FusionCachePath(t);if(File.Exists(p))File.Delete(p);}
 string SignaturePrepareCache(FusionTrack[] tracks){int done=0,existing=0,failed=0;foreach(var t in tracks){try{if(FusionHasOffline(t)){existing++;continue;}FusionCache(t);done++;}catch(Exception ex){failed++;Log("offline preparation",ex);}}return "Smart Cache · "+done+" preparati · "+existing+" già presenti · "+failed+" non copiati";}
 void FusionCache(FusionTrack t){Directory.CreateDirectory(FusionCacheDir);string target=FusionCachePath(t);if(File.Exists(target))return;long size=new FileInfo(t.path).Length;if(size<=0||size>1_000_000_000||FusionOfflineBytes()+size>10_000_000_000L)throw new InvalidOperationException("Limite cache: 1 GB per file e 10 GB totali");string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.Copy(t.path,temp,false);if(new FileInfo(temp).Length!=size)throw new InvalidOperationException("Copia incompleta");File.Move(temp,target,false);}finally{if(File.Exists(temp))File.Delete(temp);}}
 float FusionGain(string id){if(!fusionState.normalize||!fusionState.levels.TryGetValue(id,out var a)||!double.IsFinite(a.gainDb))return 1;return (float)Math.Pow(10,Math.Clamp(a.gainDb,-24,fusionState.autoAnalyze?0:8)/20);}
 static FusionLevel FusionAnalyze(string path,CancellationToken cancel=default){using var reader=new AudioFileReader(path);if(reader.TotalTime.TotalHours>2)throw new InvalidOperationException("Analisi limitata a tracce di due ore");float[] buf=new float[32768];long count=0;double sum=0,peak=0;int n;while((n=reader.Read(buf,0,buf.Length))>0){cancel.ThrowIfCancellationRequested();for(int i=0;i<n;i++){double x=buf[i];if(!double.IsFinite(x))continue;sum+=x*x;peak=Math.Max(peak,Math.Abs(x));count++;}}if(count==0||peak<=0||sum<=0)return new(0,0,0);double rms=Math.Sqrt(sum/count),gain=Math.Clamp(20*Math.Log10(Math.Pow(10,-18d/20)/rms),-24,8);gain=Math.Min(gain,20*Math.Log10(Math.Pow(10,-1d/20)/peak));return new(rms,peak,Math.Clamp(gain,-24,8));}
 sealed class FusionRateFormat:ISampleProvider {readonly ISampleProvider source;public WaveFormat WaveFormat{get;}public FusionRateFormat(ISampleProvider s,double rate){source=s;WaveFormat=NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat((int)Math.Round(s.WaveFormat.SampleRate*rate),s.WaveFormat.Channels);}public int Read(float[] b,int o,int c)=>source.Read(b,o,c);}
 ISampleProvider FusionPipeline(FusionEq eq){ISampleProvider pipeline=eq;double speed=fusionState.speed;float factor=(float)(Math.Pow(2,fusionState.pitch/12d)/speed);if(Math.Abs(speed-1)>.001)pipeline=new WdlResamplingSampleProvider(new FusionRateFormat(eq,speed),eq.WaveFormat.SampleRate);if(Math.Abs(factor-1)>.001){if(pipeline.WaveFormat.Channels>2)throw new InvalidOperationException("Tempo/pitch disponibili solo per mono o stereo");pipeline=new SmbPitchShiftingSampleProvider(pipeline,2048,8,factor);}return pipeline;}

 static string FusionId(string path)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant())));
 static FusionTrack FusionReadTrack(string path){
 path=Path.GetFullPath(path);if(!FusionExtensions.Contains(Path.GetExtension(path))||!File.Exists(path))throw new InvalidOperationException("File audio non disponibile");
 string title=Path.GetFileNameWithoutExtension(path),artist="",album="",genre="";int year=0,track=0,rate=0,bitrate=0;double duration=0;
 try{using var f=TagLib.File.Create(path);var t=f.Tag;title=string.IsNullOrWhiteSpace(t.Title)?title:t.Title;artist=string.Join(", ",t.Performers??Array.Empty<string>());album=t.Album??"";genre=string.Join(", ",t.Genres??Array.Empty<string>());year=(int)t.Year;track=(int)t.Track;duration=f.Properties.Duration.TotalSeconds;rate=f.Properties.AudioSampleRate;bitrate=f.Properties.AudioBitrate;}catch{}
 return new(FusionId(path),path,title,artist,album,genre,year,track,Math.Max(0,duration),rate,bitrate);
 }
 static string FusionArt(string path){try{using var f=TagLib.File.Create(path);var p=f.Tag.Pictures.FirstOrDefault();if(p==null||p.Data.Count>4_000_000||p.Data.Count==0)return "";string mime=p.MimeType=="image/png"?"image/png":p.MimeType=="image/jpeg"?"image/jpeg":"";return mime==""?"":"data:"+mime+";base64,"+Convert.ToBase64String(p.Data.Data);}catch{return "";}}
 static List<string> FusionScan(string folder){var options=new EnumerationOptions{RecurseSubdirectories=true,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.System,MaxRecursionDepth=24};return Directory.EnumerateFiles(folder,"*",options).Where(p=>FusionExtensions.Contains(Path.GetExtension(p))).Take(10000).ToList();}
 FusionTrack FusionGet(string id)=>fusionState.tracks.FirstOrDefault(t=>t.id==id)??throw new InvalidOperationException("Brano non trovato nella libreria");
 void FusionSend(string message="",string error=""){var tracks=fusionState.tracks.Select(x=>new{x.id,x.title,x.artist,x.album,x.genre,x.year,x.track,x.duration,x.sampleRate,x.bitrate,exists=FusionHasOffline(x)||!fusionMissing.Contains(x.id),offline=FusionHasOffline(x),added=fusionState.added.GetValueOrDefault(x.id)});Send(new{type="fusionState",tracks,queue=fusionState.queue,playlists=fusionState.playlists,favorites=fusionState.favorites,plays=fusionState.plays,ratings=fusionState.ratings,eq=fusionState.eq,eqEnabled=fusionState.eqEnabled,speed=fusionState.speed,pitch=fusionState.pitch,volumeCap=fusionState.volumeCap,normalize=fusionState.normalize,adaptiveEq=fusionState.adaptiveEq,autoAnalyze=fusionState.autoAnalyze,adaptiveGenre=localTrack==null?"":SignatureGenrePreset(localTrack.genre).Name,dsp=fusionState.dsp,exclusive=fusionState.exclusive,crossfadeSeconds=fusionState.crossfadeSeconds,gapless=fusionState.gapless,gaplessCompatible=SignatureGaplessEligible(),signal=localReader==null?null:new{sampleRate=localReader.WaveFormat.SampleRate,channels=localReader.WaveFormat.Channels,decodedBits=localReader.WaveFormat.BitsPerSample,codec=Path.GetExtension(localTrack?.path??"").TrimStart('.').ToUpperInvariant(),output=localOut is WasapiOut?"WASAPI Exclusive":"Windows WaveOut condiviso"},levels=fusionState.levels,offlineBytes=FusionOfflineBytes(),shuffle=fusionState.shuffle,repeat=fusionState.repeat,undoAvailable=SignatureCanUndo(),active=localTrack?.id,index=fusionIndex,message,error});}
 void FusionTransport()=>Send(new{type="transportState",shuffleEnabled=true,shuffle=fusionState.shuffle,repeatEnabled=true,repeat=fusionState.repeat});
 static double SignatureClampVolume(double value,int cap)=>double.IsFinite(value)?Math.Clamp(value,0,Math.Clamp(cap,0,100)/100d):0;
 static void VerifySignatureVolumeCap(){if(SignatureClampVolume(.9,60)!=.6||SignatureClampVolume(.3,60)!=.3||SignatureClampVolume(double.NaN,60)!=0||SignatureClampVolume(1,0)!=0)throw new InvalidOperationException("Volume cap failed");}
 void FusionVolume(double? volume=null,bool? muted=null){if(volume.HasValue)fusionState.volume=SignatureClampVolume(volume.Value,fusionState.volumeCap);if(muted.HasValue)fusionState.muted=muted.Value;FusionApplyVolume();if(volume.HasValue||muted.HasValue)FusionSave();Send(new{type="playerAudio",available=true,value=fusionState.volume,muted=fusionState.muted,scope="Libreria locale"});}
 void FusionApplyVolume(){float v=fusionState.muted?0:(float)SignatureClampVolume(fusionState.volume,fusionState.volumeCap);if(localReader!=null)localReader.Volume=v*localFade;if(fadingReader!=null)fadingReader.Volume=v*oldFade;signatureGapless?.SetVolume(v);}
 void FusionEndFade(){fadeToken++;var output=fadingOutput;var reader=fadingReader;fadingOutput=null;fadingReader=null;oldFade=0;localFade=1;try{output?.Stop();output?.Dispose();}catch(Exception ex){Log("fade output",ex);}try{reader?.Dispose();}catch(Exception ex){Log("fade reader",ex);}FusionApplyVolume();}
 async Task FusionRunFade(int seconds){int token=++fadeToken;double elapsed=0;long stamp=Environment.TickCount64;try{while(token==fadeToken&&fadingOutput!=null&&localOut!=null){await Task.Delay(35);if(token!=fadeToken)return;long now=Environment.TickCount64;if(localOut?.PlaybackState==PlaybackState.Playing)elapsed+=Math.Clamp((now-stamp)/1000d,0,.2);stamp=now;double x=Math.Clamp(elapsed/Math.Max(.1,seconds),0,1);localFade=(float)Math.Sin(x*Math.PI/2);oldFade=(float)Math.Cos(x*Math.PI/2);FusionApplyVolume();if(x>=1)break;}}catch(Exception ex){Log("crossfade",ex);}finally{if(token==fadeToken)FusionEndFade();}}
 void FusionDisposeOutput(){SignatureCancelAnalysis();FusionEndFade();localGeneration++;var o=localOut;localOut=null;try{o?.Stop();o?.Dispose();}catch(Exception ex){Log("fusion output",ex);}SignatureDisposeGapless();try{localReader?.Dispose();}catch(Exception ex){Log("fusion reader",ex);}localReader=null;localEq=null;}
 void FusionStop(){signatureQueueUndo=null;DisableInternalMedia();FusionDisposeOutput();localTrack=null;localArt="";fusionIndex=-1;key="";art="";lyrics="";playing=false;FusionSend();}
 void FusionClose(){FusionDisposeOutput();if(fusionLoaded)try{FusionSave();}catch(Exception ex){Log("fusion save",ex);}}
 async Task FusionPlayAt(int index,double? resume=null,bool resumePlaying=true,bool countPlay=true,int overlap=0){
 signatureQueueUndo=null;
 if(index<0||index>=fusionState.queue.Count)throw new InvalidOperationException("Posizione coda non valida");
 var item=FusionGet(fusionState.queue[index]);string path;try{path=FusionResolve(item);fusionMissing.Remove(item.id);}catch{fusionMissing.Add(item.id);throw;}
 bool canOverlap=overlap>0&&signatureGapless==null&&!fusionState.exclusive&&localOut?.PlaybackState==PlaybackState.Playing&&localReader!=null&&fadingOutput==null;
 var reader=new AudioFileReader(path);if(resume.HasValue)reader.CurrentTime=TimeSpan.FromSeconds(Math.Clamp(resume.Value,0,reader.TotalTime.TotalSeconds));var eq=new FusionEq(reader,SignatureEffectiveEq(item),fusionState.eqEnabled||fusionState.adaptiveEq,FusionGain(item.id));eq.ConfigureAdvanced(fusionState.dsp);if(fusionState.exclusive&&localOut!=null)FusionDisposeOutput();IWavePlayer output=fusionState.exclusive?new WasapiOut(AudioClientShareMode.Exclusive,false,150):new WaveOutEvent{DesiredLatency=150,NumberOfBuffers=3};
 SignatureGaplessPipe? nextPipe=SignatureGaplessEligible()&&!canOverlap?new SignatureGaplessPipe(new SignatureGaplessSlot(eq,reader,eq,item,index,path)):null;
 try{output.Init((nextPipe is null?FusionPipeline(eq):nextPipe).ToWaveProvider());reader.Volume=fusionState.muted?0:(float)fusionState.volume;}catch{output.Dispose();reader.Dispose();if(fusionState.exclusive&&localOut==null){localTrack=null;playing=false;key="";art="";lyrics="";}throw;}
 if(localTrack==null&&session!=null){try{if(session.GetPlaybackInfo().PlaybackStatus==Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)await session.TryPauseAsync();}catch{}}
 OpenTuneStopPlayback();if(canOverlap){localGeneration++;fadingOutput=localOut;fadingReader=localReader;oldFade=1;localFade=0;}else FusionDisposeOutput();localTrack=item;SignatureResetMediaKey(path);session=null;localReader=reader;localEq=eq;localOut=output;signatureGapless=nextPipe;signatureGaplessAttempt="";fusionIndex=index;localArt=FusionArt(path);key="";art="";lyrics="";
 var generation=localGeneration;output.PlaybackStopped+=(_,e)=>{_=Dispatcher.BeginInvoke(new Action(async()=>{if(generation!=localGeneration||localOut!=output)return;SignatureGaplessSync();if(e.Exception!=null){Notice("Riproduzione locale: "+e.Exception.Message);return;}try{if(localReader!=null&&localReader.CurrentTime.TotalSeconds>=localReader.TotalTime.TotalSeconds-.5)await FusionNext(true);}catch(Exception ex){Notice(ex.Message);}}));};
 try{FusionApplyVolume();if(resumePlaying)output.Play();if(canOverlap)_=FusionRunFade(overlap);if(countPlay&&!signaturePrivate)fusionState.plays[item.id]=fusionState.plays.GetValueOrDefault(item.id)+1;FusionSave();FusionTransport();FusionVolume();FusionSend("Riproduzione locale");SignatureStartAnalysis(item,path);await FusionRefresh();}catch{FusionStop();throw;}
 }
 async Task FusionReplaceQueue(List<string> ids){var old=fusionState.queue;fusionState.queue=ids;try{await FusionPlayAt(0);}catch{fusionState.queue=old;throw;}}
 void FusionToggle(){SignatureGaplessSync();if(localOut==null)return;if(localOut.PlaybackState==PlaybackState.Playing){localOut.Pause();fadingOutput?.Pause();}else{if(localReader!=null&&localReader.Position>=localReader.Length)localReader.Position=0;localOut.Play();fadingOutput?.Play();}}
 void FusionSeek(double value){SignatureGaplessSync(true);if(fadingOutput!=null)FusionEndFade();if(localReader!=null&&double.IsFinite(value))localReader.CurrentTime=TimeSpan.FromSeconds(Math.Clamp(value,0,localReader.TotalTime.TotalSeconds));}
 async Task FusionNext(bool auto,int overlap=0){SignatureGaplessSync(true);if(fusionState.queue.Count==0)return;int n=fusionIndex+1;if(auto&&fusionState.repeat==1)n=fusionIndex;else if(fusionState.shuffle&&fusionState.queue.Count>1){do{n=Random.Shared.Next(fusionState.queue.Count);}while(n==fusionIndex);}else if(n>=fusionState.queue.Count){if(fusionState.repeat==2)n=0;else{if(auto){playing=false;FusionSend("Fine coda");}return;}}await FusionPlayAt(n,overlap:overlap);}
 async Task FusionPrevious(){SignatureGaplessSync(true);if(localReader?.CurrentTime.TotalSeconds>3){FusionSeek(0);return;}if(fusionIndex>0)await FusionPlayAt(fusionIndex-1);else FusionSeek(0);}
 async Task FusionRefresh(){SignatureGaplessSync();SignatureGaplessPrepare();var t=localTrack;var reader=localReader;var output=localOut;if(t==null||reader==null||output==null)return;
 playing=output.PlaybackState==PlaybackState.Playing;var k=t.artist+" | "+t.title;bool changed=k!=key;if(changed){key=k;art=localArt;lyrics="";string lrc=Path.ChangeExtension(t.path,".lrc");try{if(File.Exists(lrc)&&new FileInfo(lrc).Length<1_048_576)lyrics=File.ReadAllText(lrc);}catch{}if(lyrics=="")_=Lyrics(t.artist,t.title,k);LiveSend(new{type="media",art,title=t.title,artist=t.artist,playing});FusionTransport();}
 PublishInternalMedia(t.title,t.artist,t.album,playing);AlphaPlayback(playing,t.title,t.artist);if(playing&&historyEnabled)RecordHistory(t.title,t.artist,t.album,"Auralith Local");
 Send(new{type="media",id=t.id,title=t.title,artist=t.artist,album=t.album,source="Auralith Local",handoffKey=signatureMediaKey,playing,rate=fusionState.speed,position=reader.CurrentTime.TotalSeconds,duration=reader.TotalTime.TotalSeconds,art,lyrics});if(changed&&art.Length>0)await MaybeAutoLock();if(!fusionBusy&&!fusionTransitioning&&fadingOutput==null&&!fusionState.exclusive&&fusionState.crossfadeSeconds>0&&playing&&reader.TotalTime.TotalSeconds>fusionState.crossfadeSeconds*2+1&&(reader.TotalTime.TotalSeconds-reader.CurrentTime.TotalSeconds)/fusionState.speed<=fusionState.crossfadeSeconds&&(reader.TotalTime.TotalSeconds-reader.CurrentTime.TotalSeconds)/fusionState.speed>.15&&(fusionIndex+1<fusionState.queue.Count||fusionState.repeat!=0||fusionState.shuffle&&fusionState.queue.Count>1)){fusionTransitioning=true;try{await FusionNext(true,fusionState.crossfadeSeconds);}catch(Exception ex){Log("crossfade transition",ex);}finally{fusionTransitioning=false;}}}
 static string FusionName(string? name){var n=(name??"").Trim();if(n.Length==0||n.Length>80||n.Any(char.IsControl))throw new InvalidOperationException("Nome playlist non valido");return n;}
 void FusionAdd(IEnumerable<FusionTrack> tracks){var map=fusionState.tracks.ToDictionary(x=>x.id);foreach(var t in tracks){if(map.Count>=10000&&!map.ContainsKey(t.id))break;if(!map.ContainsKey(t.id))fusionState.added[t.id]=DateTimeOffset.Now;fusionMissing.Remove(t.id);map[t.id]=t;}fusionState.tracks=map.Values.OrderBy(x=>x.artist).ThenBy(x=>x.album).ThenBy(x=>x.track).ThenBy(x=>x.title).ToList();}
 async Task FusionCommand(JsonElement r){
 FusionLoad();string action=r.GetProperty("action").GetString()??"";if(fusionBusy){FusionSend(error:"Libreria occupata");return;}fusionBusy=true;
 try{if(action!="read")SignatureGaplessSync(true);string id=r.TryGetProperty("id",out var p)?p.GetString()??"":"",name=r.TryGetProperty("name",out var n)?n.GetString()??"":"";
 switch(action){
 case "read":break;
 case "checkFiles":var snapshot=fusionState.tracks.ToArray();var missing=await Task.Run(()=>snapshot.Where(t=>!FusionHasOffline(t)&&!File.Exists(t.path)).Select(t=>t.id).ToArray());fusionMissing.Clear();foreach(var m in missing)fusionMissing.Add(m);FusionSend("Verifica completata · "+missing.Length+" file non disponibili");return;
 case "cacheQueue":case "cacheFavorites":
 var cacheIds=(action=="cacheQueue"?fusionState.queue.AsEnumerable():fusionState.favorites.AsEnumerable()).Distinct().Take(100).ToHashSet();var cacheTracks=fusionState.tracks.Where(t=>cacheIds.Contains(t.id)).ToArray();if(cacheTracks.Length==0)throw new InvalidOperationException("Nessun file da preparare");if(MessageBox.Show("Preparare fino a "+cacheTracks.Length+" copie offline (massimo 1 GB per file e 10 GB totali)? Gli originali e le copie esistenti non vengono cancellati.","Smart Cache",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
 var cacheReport=await Task.Run(()=>SignaturePrepareCache(cacheTracks));FusionSend(cacheReport);return;
 case "cache":var ct=FusionGet(id);await Task.Run(()=>FusionCache(ct));FusionSend("Copia offline pronta");return;
 case "uncache":var ut=FusionGet(id);if(localTrack?.id==id)throw new InvalidOperationException("Ferma il brano prima di rimuovere la copia");FusionRemoveCache(ut);FusionSend("Copia offline rimossa; originale intatto");return;
 case "rate":double speed=r.GetProperty("speed").GetDouble();int pitch=r.GetProperty("pitch").GetInt32();if(!double.IsFinite(speed)||speed<.75||speed>1.5||pitch< -5||pitch>5)throw new InvalidOperationException("Tempo o pitch non validi");double oldSpeed=fusionState.speed;int oldPitch=fusionState.pitch;fusionState.speed=speed;fusionState.pitch=pitch;try{if(localReader!=null&&localOut!=null)await FusionPlayAt(fusionIndex,localReader.CurrentTime.TotalSeconds,localOut.PlaybackState==PlaybackState.Playing,false);}catch{fusionState.speed=oldSpeed;fusionState.pitch=oldPitch;throw;}break;
 case "dsp":var dsp=JsonSerializer.Deserialize<FusionDspSettings>(r.GetProperty("value").GetRawText())??throw new InvalidOperationException("Profilo DSP non valido");if(!FusionValidDsp(dsp))throw new InvalidOperationException("Parametri DSP fuori intervallo");fusionState.dsp=dsp;localEq?.ConfigureAdvanced(dsp);break;
 case "gapless":if(localTrack!=null)throw new InvalidOperationException("Ferma il player locale prima di cambiare Gapless");fusionState.gapless=r.GetProperty("value").GetBoolean();if(fusionState.gapless)fusionState.crossfadeSeconds=0;break;
 case "crossfade":fusionState.crossfadeSeconds=Math.Clamp(r.GetProperty("value").GetInt32(),0,10);if(fusionState.crossfadeSeconds>0)fusionState.gapless=false;break;
 case "exclusive":if(localTrack!=null)throw new InvalidOperationException("Ferma la riproduzione locale prima di cambiare uscita.");fusionState.exclusive=r.GetProperty("value").GetBoolean();break;
 case "volumeCap":int cap=r.GetProperty("value").GetInt32();if(cap<0||cap>100)throw new InvalidOperationException("Limite volume non valido");fusionState.volumeCap=cap;FusionVolume(SignatureClampVolume(fusionState.volume,cap));break;
 case "adaptiveEq":fusionState.adaptiveEq=r.GetProperty("value").GetBoolean();SignatureApplyLocalEq();break;
 case "autoAnalyze":fusionState.autoAnalyze=r.GetProperty("value").GetBoolean();if(fusionState.autoAnalyze)fusionState.normalize=true;else SignatureCancelAnalysis();SignatureApplyLocalEq();if(localTrack!=null&&fusionState.autoAnalyze)SignatureStartAnalysis(localTrack,FusionResolve(localTrack));break;
 case "normalize":fusionState.normalize=r.GetProperty("value").GetBoolean();if(!fusionState.normalize){fusionState.autoAnalyze=false;SignatureCancelAnalysis();}SignatureApplyLocalEq();break;
 case "analyze":var at=FusionGet(id);var ap=FusionResolve(at);var result=await Task.Run(()=>FusionAnalyze(ap));fusionState.levels[id]=result;if(localTrack?.id==id)SignatureApplyLocalEq();FusionSave();FusionSend("Analisi RMS completata · "+result.gainDb.ToString("0.0")+" dB");return;
 case "importFiles":case "importFolder":case "importM3u":
 List<string> paths=new();if(action=="importFolder"){using var dlg=new System.Windows.Forms.FolderBrowserDialog{Description="Seleziona cartella musicale"};if(dlg.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;paths=await Task.Run(()=>FusionScan(dlg.SelectedPath));}
 else{var dlg=new OpenFileDialog{Multiselect=action=="importFiles",Filter=action=="importM3u"?"Playlist M3U (*.m3u;*.m3u8)|*.m3u;*.m3u8":"Audio (*.mp3;*.flac;*.wav;*.m4a;*.aac;*.aiff;*.wma;*.ogg;*.opus)|*.mp3;*.flac;*.wav;*.m4a;*.aac;*.aiff;*.wma;*.ogg;*.opus|Tutti i file|*.*"};if(dlg.ShowDialog(this)!=true)return;
 if(action=="importM3u"){if(new FileInfo(dlg.FileName).Length>2_000_000)throw new InvalidOperationException("Playlist troppo grande");var parent=Path.GetDirectoryName(dlg.FileName)!;paths=File.ReadLines(dlg.FileName).Select(x=>x.Trim()).Where(x=>x.Length>0&&!x.StartsWith("#")&&!x.Contains("://")).Select(x=>Path.GetFullPath(Path.IsPathRooted(x)?x:Path.Combine(parent,x))).Where(File.Exists).Take(10000).ToList();name=FusionName(Path.GetFileNameWithoutExtension(dlg.FileName));}
 else paths=dlg.FileNames.ToList();}
 var items=await Task.Run(()=>paths.Distinct(StringComparer.OrdinalIgnoreCase).Where(x=>FusionExtensions.Contains(Path.GetExtension(x))).Select(FusionReadTrack).ToList());FusionAdd(items);if(action=="importM3u")fusionState.playlists[name]=items.Select(t=>t.id).Distinct().ToList();FusionSave();FusionSend(items.Count+" file importati");return;
 case "play":FusionGet(id);await FusionReplaceQueue(new(){id});return;
 case "playList":case "playIds":
 var ids=action=="playList"?(fusionState.playlists.TryGetValue(name,out var playlist)?playlist.ToList():throw new InvalidOperationException("Playlist non trovata")):r.GetProperty("ids").EnumerateArray().Select(x=>x.GetString()??"").Take(10000).ToList();
 var known=fusionState.tracks.Select(t=>t.id).ToHashSet();ids=ids.Where(known.Contains).ToList();if(ids.Count==0)throw new InvalidOperationException("Nessun brano");await FusionReplaceQueue(ids);return;
 case "enqueue":signatureQueueUndo=null;FusionGet(id);if(fusionState.queue.Count>=10000)throw new InvalidOperationException("Coda piena");fusionState.queue.Add(id);break;
 case "queuePlay":await FusionPlayAt(r.GetProperty("index").GetInt32());return;
 case "queueUndo":SignatureUndoQueue();break;
 case "queueRemove":case "queueMove":
 var undoBefore=fusionState.queue.ToArray();int undoIndex=fusionIndex;
 int from=r.GetProperty("index").GetInt32();if(from<0||from>=fusionState.queue.Count)throw new InvalidOperationException("Coda cambiata");if(action=="queueRemove"){if(from==fusionIndex&&localTrack!=null)throw new InvalidOperationException("Non puoi rimuovere il brano in riproduzione");fusionState.queue.RemoveAt(from);if(from<fusionIndex)fusionIndex--;}else{int to=r.GetProperty("to").GetInt32();if(to<0||to>=fusionState.queue.Count)throw new InvalidOperationException("Posizione non valida");var moved=fusionState.queue[from];fusionState.queue.RemoveAt(from);fusionState.queue.Insert(to,moved);if(fusionIndex==from)fusionIndex=to;else if(from<fusionIndex&&to>=fusionIndex)fusionIndex--;else if(from>fusionIndex&&to<=fusionIndex)fusionIndex++;}SignatureRememberQueue(undoBefore,undoIndex);break;
 case "clearQueue":var clearBefore=fusionState.queue.ToArray();int clearIndex=fusionIndex;if(localTrack!=null){fusionState.queue=new(){localTrack.id};fusionIndex=0;}else fusionState.queue.Clear();SignatureRememberQueue(clearBefore,clearIndex);break;
 case "stop":FusionStop();return;
 case "favorite":FusionGet(id);if(!fusionState.favorites.Add(id))fusionState.favorites.Remove(id);break;
 case "rating":FusionGet(id);fusionState.ratings[id]=Math.Clamp(r.GetProperty("value").GetInt32(),0,5);break;
 case "newPlaylist":if(fusionState.playlists.Count>=200)throw new InvalidOperationException("Limite playlist raggiunto");name=FusionName(name);if(!fusionState.playlists.TryAdd(name,new()))throw new InvalidOperationException("Nome già esistente");break;
 case "addPlaylist":FusionGet(id);if(!fusionState.playlists.TryGetValue(name,out var list))throw new InvalidOperationException("Playlist non trovata");if(!list.Contains(id))list.Add(id);break;
 case "removePlaylistTrack":if(fusionState.playlists.TryGetValue(name,out var l))l.RemoveAll(x=>x==id);break;
 case "deletePlaylist":fusionState.playlists.Remove(name);break;
 case "exportM3u":if(!fusionState.playlists.TryGetValue(name,out var export))throw new InvalidOperationException("Playlist non trovata");var save=new SaveFileDialog{FileName="Auralith-playlist.m3u8",Filter="M3U8 (*.m3u8)|*.m3u8"};if(save.ShowDialog(this)==true){var map=fusionState.tracks.ToDictionary(x=>x.id);File.WriteAllLines(save.FileName,new[]{"#EXTM3U"}.Concat(export.Where(map.ContainsKey).Select(x=>map[x].path)),Encoding.UTF8);}return;
 case "removeTrack":if(localTrack?.id==id)throw new InvalidOperationException("Ferma prima il brano");var removed=FusionGet(id);FusionRemoveCache(removed);fusionState.added.Remove(id);fusionState.levels.Remove(id);fusionState.tracks.RemoveAll(x=>x.id==id);int removedBefore=fusionState.queue.Take(Math.Max(0,fusionIndex)).Count(x=>x==id);fusionState.queue.RemoveAll(x=>x==id);fusionIndex-=removedBefore;foreach(var l2 in fusionState.playlists.Values)l2.RemoveAll(x=>x==id);fusionState.favorites.Remove(id);fusionState.plays.Remove(id);fusionState.ratings.Remove(id);break;
 case "eq":var gains=r.GetProperty("values").EnumerateArray().Select(x=>x.GetSingle()).ToArray();if(gains.Length!=10||gains.Any(x=>!float.IsFinite(x)||Math.Abs(x)>12))throw new InvalidOperationException("EQ non valido");fusionState.eq=gains;fusionState.eqEnabled=r.GetProperty("enabled").GetBoolean();fusionState.adaptiveEq=false;SignatureApplyLocalEq();break;
 case "restore":
 if(localTrack!=null)throw new InvalidOperationException("Ferma la musica locale prima del ripristino");
 var restore=new OpenFileDialog{Filter="Backup Auralith (*.json)|*.json"};if(restore.ShowDialog(this)!=true)return;
 if(new FileInfo(restore.FileName).Length>30_000_000)throw new InvalidOperationException("Backup troppo grande");
 var incoming=JsonSerializer.Deserialize<FusionData>(File.ReadAllText(restore.FileName))??throw new InvalidOperationException("Backup non valido");
 if(incoming.tracks==null||incoming.tracks.Count>10000||incoming.tracks.Any(x=>x==null||!Path.IsPathFullyQualified(x.path)||!FusionExtensions.Contains(Path.GetExtension(x.path))||x.id!=FusionId(x.path))||incoming.tracks.Select(x=>x.id).Distinct().Count()!=incoming.tracks.Count||incoming.eq==null||incoming.eq.Length!=10||incoming.eq.Any(x=>!float.IsFinite(x)||Math.Abs(x)>12)||incoming.queue==null||incoming.queue.Count>10000||incoming.playlists==null||incoming.playlists.Count>200||incoming.playlists.Any(x=>x.Value==null||x.Value.Count>10000)||incoming.favorites==null||incoming.ratings==null||incoming.plays==null||!double.IsFinite(incoming.volume)||incoming.volume<0||incoming.volume>1||incoming.repeat<0||incoming.repeat>2||!double.IsFinite(incoming.speed)||incoming.speed<.75||incoming.speed>1.5||incoming.pitch< -5||incoming.pitch>5)throw new InvalidOperationException("Backup non compatibile");
 if(MessageBox.Show("Sostituire la libreria locale, le playlist e l’EQ con il backup? I file audio originali non saranno toccati.","Auralith",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
 var valid=incoming.tracks.Select(x=>x.id).ToHashSet();incoming.queue.RemoveAll(x=>!valid.Contains(x));foreach(var v in incoming.playlists.Values)v.RemoveAll(x=>!valid.Contains(x));incoming.favorites.IntersectWith(valid);
 if(File.Exists(FusionPath))File.Copy(FusionPath,FusionPath+".before-restore",true);incoming.levels??=new();incoming.added??=new();incoming.dsp??=new();if(!FusionValidDsp(incoming.dsp))throw new InvalidOperationException("DSP del backup non valido");incoming.crossfadeSeconds=Math.Clamp(incoming.crossfadeSeconds,0,10);incoming.volumeCap=Math.Min(fusionState.volumeCap,Math.Clamp(incoming.volumeCap,0,100));incoming.volume=SignatureClampVolume(incoming.volume,incoming.volumeCap);fusionState=incoming;fusionMissing.Clear();FusionSave();FusionSend("Backup ripristinato");return;
 case "backup":var dest=new SaveFileDialog{FileName="Auralith-library.json",Filter="Backup JSON (*.json)|*.json"};if(dest.ShowDialog(this)==true){File.WriteAllText(dest.FileName,JsonSerializer.Serialize(fusionState));FusionSend("Backup esportato");}return;
 default:throw new InvalidOperationException("Comando libreria non supportato");
 }
 FusionSave();FusionSend();
 }catch(Exception ex){Log("fusion",ex);FusionSend(error:ex.Message);}finally{fusionBusy=false;}
 }
 static bool FusionValidDsp(FusionDspSettings d)=>d.filters!=null&&d.filters.Count<=16&&d.filters.All(x=>x!=null&&float.IsFinite(x.hz)&&x.hz>=20&&x.hz<=20000&&float.IsFinite(x.gain)&&Math.Abs(x.gain)<=18&&float.IsFinite(x.q)&&x.q>=.1f&&x.q<=20)&&float.IsFinite(d.preamp)&&d.preamp>=-24&&d.preamp<=6&&float.IsFinite(d.threshold)&&d.threshold>=-60&&d.threshold<=0&&float.IsFinite(d.ratio)&&d.ratio>=1&&d.ratio<=20&&float.IsFinite(d.ceiling)&&d.ceiling>=-12&&d.ceiling<=0;
 sealed class FusionEq:ISampleProvider{
 readonly ISampleProvider source;readonly object gate=new();BiQuadFilter[][] filters=Array.Empty<BiQuadFilter[]>();bool enabled;float headroom=1,gain=1;FusionDspSettings advanced=new();BiQuadFilter[][] parametric=Array.Empty<BiQuadFilter[]>();float envelope=0,compressionGain=1,preampGain=1,limitGain=1,attack=.99f,release=.999f;
 public FusionEq(ISampleProvider s,float[] gains,bool on,float g){source=s;Configure(gains,on,g);}
 public WaveFormat WaveFormat=>source.WaveFormat;
 public void Configure(float[] gains,bool on,float g){lock(gate){enabled=on;gain=g;headroom=(float)Math.Pow(10,-Math.Max(0,gains.Max())/20);filters=Enumerable.Range(0,WaveFormat.Channels).Select(_=>FusionHz.Select((hz,i)=>BiQuadFilter.PeakingEQ(WaveFormat.SampleRate,Math.Min(hz,WaveFormat.SampleRate*.45f),1f,gains[i])).ToArray()).ToArray();}}
 public void ConfigureAdvanced(FusionDspSettings settings){lock(gate){advanced=settings;preampGain=(float)Math.Pow(10,settings.preamp/20);limitGain=(float)Math.Pow(10,settings.ceiling/20);attack=(float)Math.Exp(-1.0/(WaveFormat.SampleRate*.008));release=(float)Math.Exp(-1.0/(WaveFormat.SampleRate*.100));parametric=Enumerable.Range(0,WaveFormat.Channels).Select(_=>settings.filters.Select(p=>BiQuadFilter.PeakingEQ(WaveFormat.SampleRate,Math.Min(p.hz,WaveFormat.SampleRate*.45f),p.q,p.gain)).ToArray()).ToArray();envelope=0;compressionGain=1;}}
 public int Read(float[] buffer,int offset,int count){int n=source.Read(buffer,offset,count);lock(gate){if(!enabled&&gain==1&&advanced.filters.Count==0&&advanced.preamp==0&&!advanced.compressor&&!advanced.limiter)return n;int channels=WaveFormat.Channels;for(int i=0;i<n;i+=channels){float peak=0;int frame=Math.Min(channels,n-i);for(int ch=0;ch<frame;ch++){int index=offset+i+ch;float sample=buffer[index]*gain*(enabled?headroom:1)*preampGain;if(enabled)foreach(var f in filters[ch])sample=f.Transform(sample);if(parametric.Length>ch)foreach(var f in parametric[ch])sample=f.Transform(sample);buffer[index]=sample;peak=Math.Max(peak,Math.Abs(sample));}if(advanced.compressor){float coeff=peak>envelope?attack:release;envelope=coeff*envelope+(1-coeff)*peak;double db=20*Math.Log10(Math.Max(1e-8,envelope));float target=(float)Math.Pow(10,-Math.Max(0,db-advanced.threshold)*(1-1/advanced.ratio)/20);coeff=target<compressionGain?attack:release;compressionGain=coeff*compressionGain+(1-coeff)*target;}else compressionGain=1;float ceiling=advanced.limiter?limitGain:1;for(int ch=0;ch<frame;ch++){int index=offset+i+ch;buffer[index]=Math.Clamp(buffer[index]*compressionGain,-ceiling,ceiling);}}}return n;}
 }
}
