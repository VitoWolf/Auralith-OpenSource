using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;

partial class Wolf {
 const string ReleaseRepo="VitoWolf/Auralith";
 bool githubUpdateBusy;
 string githubCandidate="";
 static async Task<string> GitHubCli(TimeSpan timeout,params string[] args){
  var start=new ProcessStartInfo("gh.exe"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
  start.Environment["GH_PROMPT_DISABLED"]="1";
  foreach(var arg in args)start.ArgumentList.Add(arg);
  using var p=new Process{StartInfo=start};
  try{p.Start();}catch(System.ComponentModel.Win32Exception){throw new InvalidOperationException("GitHub CLI non disponibile. Installa gh tramite un canale autorizzato e accedi a GitHub.");}
  var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
  using var ct=new CancellationTokenSource(timeout);
  try{await p.WaitForExitAsync(ct.Token);}catch(OperationCanceledException){try{p.Kill(true);}catch{}throw new TimeoutException("GitHub non ha risposto entro il limite.");}
  await stderr;
  if(p.ExitCode!=0)throw new InvalidOperationException("GitHub non accessibile, nessuna release pubblicata o accesso scaduto. Verifica gh auth status e i permessi su "+ReleaseRepo+".");
  return await stdout;
 }
 static async Task<string> LatestRelease(){
  string json=await GitHubCli(TimeSpan.FromSeconds(25),"release","list","--repo",ReleaseRepo,"--limit","100","--json","tagName,isDraft,isPrerelease");
  using(var list=JsonDocument.Parse(json)){var tags=list.RootElement.EnumerateArray().Where(x=>!x.GetProperty("isDraft").GetBoolean()&&x.GetProperty("isPrerelease").GetBoolean()).Select(x=>x.GetProperty("tagName").GetString()??"").Where(x=>Regex.IsMatch(x,@"^full-v0\.[0-9]+\.[0-9]+-alpha$")).OrderByDescending(x=>Version.Parse(x.Substring(6,x.Length-12))).ToArray();if(tags.Length==0)throw new InvalidOperationException("Nessuna release Full Alpha pubblicata.");json=await GitHubCli(TimeSpan.FromSeconds(25),"release","view",tags[0],"--repo",ReleaseRepo,"--json","tagName,isDraft,isPrerelease,assets");}
  using var doc=JsonDocument.Parse(json);var r=doc.RootElement;
  string tag=r.GetProperty("tagName").GetString()??"";
  if(r.GetProperty("isDraft").GetBoolean()||!r.GetProperty("isPrerelease").GetBoolean()||!Regex.IsMatch(tag,@"^full-v0\.[0-9]+\.[0-9]+-alpha$"))throw new InvalidOperationException("Nessuna release Full Alpha valida.");
  var names=r.GetProperty("assets").EnumerateArray().Select(x=>x.GetProperty("name").GetString()).ToArray();
  if(!names.Contains("AuralithFullSetup.exe")||!names.Contains("SHA256SUMS.txt"))throw new InvalidOperationException("Release incompleta.");
  return tag.Substring(6,tag.Length-12);
 }
 async Task GitHubUpdateCheck(){
  if(githubUpdateBusy)return;githubUpdateBusy=true;
  try{githubCandidate="";string version=await LatestRelease();bool available=Version.Parse(version)>Version.Parse(BuildVersion);if(available)githubCandidate=version;Send(new{type="githubUpdateState",available,version,message=available?"Auralith "+version+" disponibile su GitHub":"Auralith "+BuildVersion+" è aggiornato"});}
  catch(Exception ex){Send(new{type="githubUpdateState",available=false,message=ex.Message});}
  finally{githubUpdateBusy=false;}
 }
 async Task GitHubUpdateApply(string version){
  if(githubUpdateBusy)return;githubUpdateBusy=true;string stage="";
  try{
   if(version!=githubCandidate||!Version.TryParse(version,out var v)||v<=Version.Parse(BuildVersion)||await LatestRelease()!=version)throw new InvalidOperationException("La release è cambiata. Controlla di nuovo.");
   if(MessageBox.Show("Scaricare e installare Auralith "+version+" dal repository privato VitoWolf/Auralith? La build attuale resta disponibile per il rollback.","Auralith",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
   stage=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AuralithFull","Downloads",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(stage);
   Send(new{type="githubUpdateState",available=false,message="Download e verifica della build Windows…"});
   await GitHubCli(TimeSpan.FromMinutes(8),"release","download","full-v"+version+"-alpha","--repo",ReleaseRepo,"--pattern","AuralithFullSetup.exe","--pattern","SHA256SUMS.txt","--dir",stage);
   string exe=Path.Combine(stage,"AuralithFullSetup.exe"),sums=Path.Combine(stage,"SHA256SUMS.txt");
   if(!File.Exists(exe)||!File.Exists(sums)||new FileInfo(sums).Length>65536||new FileInfo(exe).Length>500_000_000)throw new InvalidOperationException("Pacchetto incompleto o troppo grande.");
   var matches=File.ReadAllLines(sums).Select(x=>Regex.Match(x,@"^([a-fA-F0-9]{64})\s+\*?AuralithFullSetup\.exe$")).Where(x=>x.Success).ToArray();
   if(matches.Length!=1)throw new InvalidOperationException("Checksum installer non valido.");
   string hash;using(var stream=File.OpenRead(exe)){hash=Convert.ToHexString(await SHA256.HashDataAsync(stream));}
   if(!string.Equals(hash,matches[0].Groups[1].Value,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Checksum diverso: aggiornamento annullato.");
   var psi=new ProcessStartInfo(exe){UseShellExecute=true,WorkingDirectory=stage};foreach(string arg in new[]{"-mode","Install","-pid",Environment.ProcessId.ToString(),"-current",BuildVersion})psi.ArgumentList.Add(arg);
   if(Process.Start(psi)==null)throw new InvalidOperationException("Impossibile avviare l’aggiornamento.");
   stage="";githubCandidate="";trayMode=false;timer.Stop();Close();
  }catch(Exception ex){Send(new{type="githubUpdateState",available=false,message=ex.Message});}
  finally{if(stage!="")try{Directory.Delete(stage,true);}catch{}githubUpdateBusy=false;}
 }
}
