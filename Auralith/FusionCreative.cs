using System.IO;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Windows;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
partial class Wolf {
 sealed record CreativeItem(string id,string name,string ext);
 sealed record ShelfItem(string id,string name,string path);
 sealed class CreativeData {public List<CreativeItem> walls{get;set;}=new();public List<ShelfItem> shelf{get;set;}=new();}
 CreativeData creative=new();bool creativeLoaded,creativeBusy;
 string creativeDir=>Path.Combine(dir,"FusionMedia");
 string creativePath=>Path.Combine(dir,"fusion-creative.json");
 string MotionId(string k)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(k)));
 void InitFusionCreative(){Directory.CreateDirectory(creativeDir);web.CoreWebView2.SetVirtualHostNameToFolderMapping("media.wolf.local",creativeDir,CoreWebView2HostResourceAccessKind.DenyCors);}
 void CreativeLoad(){if(creativeLoaded)return;creativeLoaded=true;try{if(File.Exists(creativePath)&&new FileInfo(creativePath).Length<2_000_000)creative=JsonSerializer.Deserialize<CreativeData>(File.ReadAllText(creativePath))??new();}catch(Exception ex){Log("creative",ex);creative=new();}}
 void CreativeSave()=>AlphaSave(creativePath,creative);
 static string MediaUrl(string id,string ext)=>"https://media.wolf.local/"+id+ext;
 string CurrentMotion(){if(key=="")return "";var id=MotionId(key);foreach(var ext in new[]{".mp4",".webm"})if(File.Exists(Path.Combine(creativeDir,id+ext)))return MediaUrl(id,ext);return "";}
 static bool SignatureValidLrc(string text){
  if(string.IsNullOrWhiteSpace(text)||Encoding.UTF8.GetByteCount(text)>262144)return false;
  var rows=text.Split('\n');if(rows.Length>1000)return false;double previous=-1;int count=0;
  foreach(string raw in rows){string line=raw.Trim();if(line=="")continue;var match=System.Text.RegularExpressions.Regex.Match(line,@"\A\[(\d{1,4}):([0-5]\d)\.(\d{2})\](.+)\z");if(!match.Success||string.IsNullOrWhiteSpace(match.Groups[4].Value))return false;double time=int.Parse(match.Groups[1].Value)*60+int.Parse(match.Groups[2].Value)+int.Parse(match.Groups[3].Value)/100d;if(time>86400||time<previous)return false;previous=time;count++;}
  return count>0;
 }
 string SecondaryPath(string track)=>Path.Combine(dir,"Lyrics",MotionId(track)+".secondary.lrc");
 string SecondaryText(){if(key=="")return "";try{string p=SecondaryPath(key);return File.Exists(p)&&new FileInfo(p).Length<1_048_576?File.ReadAllText(p):"";}catch{return "";}}
 void SendSecondary()=>Send(new{type="fusionSecondary",track=key,text=SecondaryText()});
 void CreativeSend(string message="",string error=""){Send(new{type="fusionCreative",motion=CurrentMotion(),walls=creative.walls.Where(x=>System.Text.RegularExpressions.Regex.IsMatch(x.id,@"^[A-F0-9]{64}$")&&(x.ext==".jpg"||x.ext==".png")&&File.Exists(Path.Combine(creativeDir,x.id+x.ext))).Select(x=>new{x.id,x.name,url=MediaUrl(x.id,x.ext)}),shelf=creative.shelf.Select(x=>new{x.id,x.name,available=File.Exists(x.path)||Directory.Exists(x.path)}),message,error});}
 async Task FusionCreativeCommand(JsonElement r){CreativeLoad();string action=r.GetProperty("action").GetString()??"";if(action=="motionRead"){Send(new{type="fusionMotion",track=key,url=CurrentMotion()});SendSecondary();return;}if(creativeBusy)return;creativeBusy=true;
 try{string id=r.TryGetProperty("id",out var prop)?prop.GetString()??"":"";
 switch(action){
 case "read":SendSecondary();break;
 case "lyricsDraftRead":if(key=="")throw new InvalidOperationException("Avvia un brano prima di creare il testo");Send(new{type="signatureLyricsDraft",track=key,text=SecondaryText()});return;
 case "lyricsDraftSave":case "lyricsDraftExport":
 var draftTrack=FS(r,"track");if(key==""||draftTrack!=key)throw new InvalidOperationException("Il brano è cambiato: nessun testo salvato");
 var draft=FS(r,"text");if(!SignatureValidLrc(draft))throw new InvalidOperationException("LRC non valido: controlla tempi e righe");
 if(action=="lyricsDraftExport"){var file=new SaveFileDialog{FileName="Auralith-lyrics.lrc",Filter="Testi LRC (*.lrc)|*.lrc",DefaultExt=".lrc"};if(file.ShowDialog(this)!=true)return;if(key!=draftTrack)throw new InvalidOperationException("Il brano è cambiato");File.WriteAllText(file.FileName,draft,new UTF8Encoding(false));}
 else{if(File.Exists(SecondaryPath(draftTrack))&&MessageBox.Show("Sostituire il testo secondario associato a questo brano?","Lyrics Studio",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;if(key!=draftTrack)throw new InvalidOperationException("Il brano è cambiato");Directory.CreateDirectory(Path.Combine(dir,"Lyrics"));string dest=SecondaryPath(draftTrack),temp=dest+".tmp";File.WriteAllText(temp,draft,new UTF8Encoding(false));File.Move(temp,dest,true);SendSecondary();}
 Send(new{type="signatureLyricsStatus",track=draftTrack,message=action=="lyricsDraftSave"?"Testo sincronizzato salvato":"File LRC esportato"});return;
 case "secondaryImport":
 if(key=="")throw new InvalidOperationException("Avvia il brano prima di importare una seconda traccia testuale");
 string lyricTrack=key;var lrc=new OpenFileDialog{Filter="Testi LRC (*.lrc)|*.lrc"};if(lrc.ShowDialog(this)!=true)return;
 if(new FileInfo(lrc.FileName).Length>=1_048_576)throw new InvalidOperationException("LRC troppo grande");
 string raw=File.ReadAllText(lrc.FileName);if(!System.Text.RegularExpressions.Regex.IsMatch(raw,@"\[\d+:\d+(?:\.\d+)?\]"))throw new InvalidOperationException("Il testo secondario deve essere sincronizzato LRC");
 Directory.CreateDirectory(Path.Combine(dir,"Lyrics"));File.WriteAllText(SecondaryPath(lyricTrack),raw);SendSecondary();CreativeSend("Testo secondario importato");return;
 case "secondaryRemove":if(key!=""){string p=SecondaryPath(key);if(File.Exists(p))File.Delete(p);}SendSecondary();break;
 case "motionImport":
 if(key=="")throw new InvalidOperationException("Avvia un brano prima di associare il video");
 string track=key;var video=new OpenFileDialog{Filter="Video locali (*.mp4;*.webm)|*.mp4;*.webm"};if(video.ShowDialog(this)!=true)return;
 string ext=Path.GetExtension(video.FileName).ToLowerInvariant();if(ext!=".mp4"&&ext!=".webm")throw new InvalidOperationException("Formato non supportato");
 if(new FileInfo(video.FileName).Length>100_000_000)throw new InvalidOperationException("Video superiore a 100 MB");
 string hash=MotionId(track),target=Path.Combine(creativeDir,hash+ext);await Task.Run(()=>{string temp=target+".tmp";File.Copy(video.FileName,temp,true);File.Move(temp,target,true);foreach(var other in new[]{".mp4",".webm"})if(other!=ext&&File.Exists(Path.Combine(creativeDir,hash+other)))File.Delete(Path.Combine(creativeDir,hash+other));});CreativeSend("Canvas personale associato al brano");return;
 case "motionRemove":if(key!=""){var h=MotionId(key);foreach(var e in new[]{".mp4",".webm"}){string p=Path.Combine(creativeDir,h+e);if(File.Exists(p))File.Delete(p);}}break;
 case "wallImport":
 if(creative.walls.Count>=50)throw new InvalidOperationException("Limite di 50 immagini");
 var img=new OpenFileDialog{Filter="Immagini (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png"};if(img.ShowDialog(this)!=true)return;
 if(new FileInfo(img.FileName).Length>25_000_000)throw new InvalidOperationException("Immagine superiore a 25 MB");
 string suffix=Path.GetExtension(img.FileName).ToLowerInvariant()==".png"?".png":".jpg";string wid=MotionId(Guid.NewGuid().ToString("N"));File.Copy(img.FileName,Path.Combine(creativeDir,wid+suffix));creative.walls.Add(new(wid,Path.GetFileNameWithoutExtension(img.FileName),suffix));break;
 case "wallApply":
 var w=creative.walls.FirstOrDefault(x=>x.id==id)??throw new InvalidOperationException("Immagine non trovata");if(!System.Text.RegularExpressions.Regex.IsMatch(w.id,@"^[A-F0-9]{64}$")||(w.ext!=".jpg"&&w.ext!=".png"))throw new InvalidOperationException("Immagine non valida");
 string path=Path.Combine(creativeDir,w.id+w.ext);if(!File.Exists(path))throw new InvalidOperationException("Immagine non disponibile");var sf=await Windows.Storage.StorageFile.GetFileFromPathAsync(path);bool applied=false;try{if(Windows.System.UserProfile.UserProfilePersonalizationSettings.IsSupported())applied=await Windows.System.UserProfile.UserProfilePersonalizationSettings.Current.TrySetWallpaperImageAsync(sf);}catch{}
 if(!applied)applied=SystemParametersInfo(20,0,path,3);if(!applied)throw new InvalidOperationException("Windows ha rifiutato lo sfondo");StopLive();CreativeSend("Sfondo applicato");return;
 case "wallRemove":var entry=creative.walls.FirstOrDefault(x=>x.id==id);if(entry!=null){creative.walls.Remove(entry);if(System.Text.RegularExpressions.Regex.IsMatch(entry.id,@"^[A-F0-9]{64}$")&&(entry.ext==".jpg"||entry.ext==".png")){string p=Path.Combine(creativeDir,entry.id+entry.ext);if(File.Exists(p))File.Delete(p);}}break;
 case "shelfAdd":if(creative.shelf.Count>=100)throw new InvalidOperationException("Limite file shelf");var pick=new OpenFileDialog{Multiselect=true,Filter="Tutti i file|*.*"};if(pick.ShowDialog(this)!=true)return;foreach(var p in pick.FileNames.Take(100-creative.shelf.Count))if(!creative.shelf.Any(x=>x.path.Equals(p,StringComparison.OrdinalIgnoreCase)))creative.shelf.Add(new(Guid.NewGuid().ToString("N"),Path.GetFileName(p),p));break;
 case "shelfRemove":creative.shelf.RemoveAll(x=>x.id==id);break;
 case "shelfReveal":var item=creative.shelf.FirstOrDefault(x=>x.id==id)??throw new InvalidOperationException("File non trovato");if(!File.Exists(item.path))throw new InvalidOperationException("File non disponibile");var psi=new ProcessStartInfo("explorer.exe"){UseShellExecute=true};psi.ArgumentList.Add("/select,"+item.path);Process.Start(psi);return;
 default:throw new InvalidOperationException("Azione Creative Studio non supportata");
 }CreativeSave();CreativeSend();
 }catch(Exception ex){Log("creative studio",ex);if(action.StartsWith("lyricsDraft",StringComparison.Ordinal))Send(new{type="signatureLyricsStatus",error=ex.Message});else CreativeSend(error:ex.Message);}finally{creativeBusy=false;}}
}
