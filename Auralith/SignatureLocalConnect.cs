using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

partial class Wolf {
 const string SignatureLocalConnectUrl="http://127.0.0.1:8787";
 Process? signatureLocalRelay;
 Task? signatureLocalStarting;
 bool signatureLocalClosing;
 string signatureLocalInstance="";
 string SignatureLocalData=>Path.Combine(dir,"Connect","relay.json");
 static bool SignatureLocalHealth(string json,string instance){
  try{using var doc=JsonDocument.Parse(json);var root=doc.RootElement;return FF(root,"ok")&&FN(root,"protocol")==1&&FS(root,"instance")==instance&&instance.Length==32;}catch{return false;}
 }
 static bool SignatureLocalSnapshot(string source){
  try{var info=new FileInfo(source);if(!info.Exists||info.Length<=0||info.Length>128L*1024*1024)return false;using var input=File.OpenRead(source);using var doc=JsonDocument.Parse(input);return FN(doc.RootElement,"version")==1&&doc.RootElement.TryGetProperty("accounts",out var a)&&a.ValueKind==JsonValueKind.Array&&a.GetArrayLength()<=100;}catch{return false;}
 }
 static void SignatureLocalMigrate(string destination,IEnumerable<string> candidates){
  if(File.Exists(destination))return;
  foreach(string source in candidates){
   if(!File.Exists(source))continue;
   if(!SignatureLocalSnapshot(source))throw new InvalidOperationException("Archivio Connect precedente non valido: conserva il file e verifica il backup.");
   Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
   var tmp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{File.Copy(source,tmp,false);if(!SignatureLocalSnapshot(tmp))throw new InvalidOperationException("Copia Connect non valida");File.Move(tmp,destination,false);}finally{if(File.Exists(tmp))File.Delete(tmp);}
   return;
  }
 }
 async Task<bool> SignatureLocalReady(){
  if(signatureLocalRelay is not {HasExited:false}||signatureLocalInstance.Length!=32)return false;
  try{using var handler=new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false};using var client=new HttpClient(handler){Timeout=TimeSpan.FromMilliseconds(850)};using var response=await client.GetAsync(SignatureLocalConnectUrl+"/healthz");return response.IsSuccessStatusCode&&SignatureLocalHealth(await response.Content.ReadAsStringAsync(),signatureLocalInstance);}catch{return false;}
 }
 async Task SignatureLocalEnsure(bool existing){
  if(signatureLocalClosing)throw new InvalidOperationException("Auralith in chiusura");
  if(signatureLocalStarting!=null){await signatureLocalStarting;return;}
  var work=SignatureLocalStart(existing);signatureLocalStarting=work;
  try{await work;}finally{if(ReferenceEquals(signatureLocalStarting,work))signatureLocalStarting=null;}
 }
 async Task SignatureLocalStart(bool existing,string? testData=null){
  if(await SignatureLocalReady())return;
  if(signatureLocalClosing)throw new InvalidOperationException("Auralith in chiusura");
  SignatureLocalStopProcess();
  var relay=Path.Combine(AppContext.BaseDirectory,"ConnectRelay","server.js");
  var node=Path.Combine(AppContext.BaseDirectory,"ConnectRuntime","node.exe");
  if(!File.Exists(relay)||!File.Exists(node))throw new InvalidOperationException("Runtime Connect mancante: reinstalla il pacchetto Signature completo.");
  var current=Path.Combine(AppContext.BaseDirectory,"ConnectRelay","auralith-connect-data","relay.json");
  var previous=Path.Combine(Path.GetDirectoryName(dir)!,"Previous","ConnectRelay","auralith-connect-data","relay.json");
  string data=testData??SignatureLocalData;
  if(testData==null)SignatureLocalMigrate(data,new[]{current,previous});
  if(existing&&!File.Exists(data))throw new InvalidOperationException("Dati dell'associazione locale non trovati. Recupera il vecchio archivio Connect prima di creare un nuovo account.");
  Directory.CreateDirectory(Path.GetDirectoryName(data)!);
  signatureLocalInstance=Guid.NewGuid().ToString("N");
  var start=new ProcessStartInfo(node){WorkingDirectory=Path.GetDirectoryName(relay)!,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,RedirectStandardError=true};
  start.ArgumentList.Add(relay);
  foreach(var name in new[]{"NODE_OPTIONS","NODE_PATH","AURALITH_SIGNUP_KEY","AURALITH_TLS_PROXY"})start.Environment.Remove(name);
  start.Environment["AURALITH_BIND"]="127.0.0.1";
  start.Environment["PORT"]="8787";
  start.Environment["AURALITH_DATA_FILE"]=data;
  start.Environment["AURALITH_PARENT_PID"]=Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);
  start.Environment["AURALITH_INSTANCE_ID"]=signatureLocalInstance;
  var child=Process.Start(start)??throw new InvalidOperationException("Avvio Connect non riuscito");
  signatureLocalRelay=child;
  var stderr=child.StandardError.ReadToEndAsync();
  try{
   long deadline=Environment.TickCount64+18000;
   while(Environment.TickCount64<deadline){
    if(signatureLocalClosing||!ReferenceEquals(signatureLocalRelay,child))throw new InvalidOperationException("Avvio Connect annullato");
    if(child.HasExited){
     string details=await stderr;
     string code=details.Contains("AURALITH_BIND_ERROR:EADDRINUSE",StringComparison.Ordinal)?"EADDRINUSE":details.Contains("AURALITH_BIND_ERROR:EACCES",StringComparison.Ordinal)?"EACCES":"";
     throw new InvalidOperationException(SignatureLocalFailure(code,child.ExitCode));
    }
    if(await SignatureLocalReady())return;
    await Task.Delay(250);
   }
   throw new InvalidOperationException("Connect avviato ma non raggiungibile su 127.0.0.1:8787. Verifica eventuali filtri di sicurezza.");
  }catch{if(ReferenceEquals(signatureLocalRelay,child))SignatureLocalStopProcess();throw;}
 }
 static string SignatureLocalFailure(string code,int exitCode)=>code switch{
  "EADDRINUSE"=>"Porta 8787 realmente occupata: un altro processo e in ascolto. Chiudilo e riprova.",
  "EACCES"=>"Windows ha negato l'apertura della porta 8787. Verifica le porte riservate o le regole di sicurezza.",
  _=>"Il server Connect si e arrestato durante l'avvio (codice "+exitCode+"). Verifica runtime e archivio locale."
 };
 async Task VerifySignatureLocalRuntime(){
  var folder=Path.Combine(Path.GetTempPath(),"auralith-connect-live-"+Guid.NewGuid().ToString("N"));
  try{
   var data=Path.Combine(folder,"relay.json");
   await SignatureLocalStart(false,data);
   if(!await SignatureLocalReady())throw new InvalidOperationException("Managed Connect not ready");
   using var handler=new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false};using var client=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(4)};
   using var response=await client.PostAsync(SignatureLocalConnectUrl+"/api/new",new StringContent("{\"name\":\"QA\"}",System.Text.Encoding.UTF8,"application/json"));
   if(!response.IsSuccessStatusCode||!File.Exists(data))throw new InvalidOperationException("Managed Connect persistence failed");
   SignatureLocalStopProcess();
   await SignatureLocalStart(true,data);
   if(!await SignatureLocalReady())throw new InvalidOperationException("Managed Connect restart failed");
   SignatureLocalStopProcess();
   using var blocked=new TcpListener(IPAddress.Loopback,8787);blocked.Server.ExclusiveAddressUse=true;blocked.Start();
   bool rejected=false;try{await SignatureLocalStart(true,data);}catch(InvalidOperationException ex){rejected=ex.Message==SignatureLocalFailure("EADDRINUSE",1)||ex.Message==SignatureLocalFailure("EACCES",1);}
   if(!rejected)throw new InvalidOperationException("Managed Connect failed to distinguish a real port conflict");
  }finally{SignatureLocalStopProcess();if(Directory.Exists(folder))Directory.Delete(folder,true);}
 }
 void SignatureLocalStopProcess(){
  var child=signatureLocalRelay;signatureLocalRelay=null;signatureLocalInstance="";
  if(child==null)return;
  try{if(!child.HasExited){child.Kill(true);child.WaitForExit(1500);}}catch(Exception ex){Log("Connect local stop",ex);}finally{child.Dispose();}
 }
 void SignatureLocalClose(){signatureLocalClosing=true;SignatureLocalStopProcess();}
 async Task<bool> SignatureLocalConnectCommand(string command,JsonElement value){
  if(command!="signatureLocalConnect")return false;
  int request=value.TryGetProperty("request",out var r)&&r.TryGetInt32(out int n)?n:0;
  try{
   string action=FS(value,"action");
   if(action!="start"&&action!="open")throw new InvalidOperationException("Comando Connect non valido");
   await SignatureLocalEnsure(FF(value,"existing"));
   if(signatureLocalClosing)return true;
   if(action=="open")Process.Start(new ProcessStartInfo(SignatureLocalConnectUrl){UseShellExecute=true});
   Send(new{type="signatureLocalConnect",request,ok=true,@base=SignatureLocalConnectUrl});
  }catch(Exception ex){if(!signatureLocalClosing)Send(new{type="signatureLocalConnect",request,ok=false,error=ex.Message});}
  return true;
 }
 static void VerifySignatureLocalConnect(){
  const string id="0123456789abcdef0123456789abcdef";
  if(!SignatureLocalHealth("{\"ok\":true,\"protocol\":1,\"instance\":\""+id+"\"}",id)||SignatureLocalHealth("{\"ok\":true,\"protocol\":1}",id)||SignatureLocalHealth("{\"ok\":true,\"protocol\":2,\"instance\":\""+id+"\"}",id))throw new InvalidOperationException("Connect identity verification failed");
  var folder=Path.Combine(Path.GetTempPath(),"auralith-local-connect-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(folder);
  try{var old=Path.Combine(folder,"old.json");var dest=Path.Combine(folder,"data","relay.json");File.WriteAllText(old,"{\"version\":1,\"accounts\":[]}");SignatureLocalMigrate(dest,new[]{old});if(!File.Exists(old)||File.ReadAllText(dest)!=File.ReadAllText(old))throw new InvalidOperationException("Connect migration failed");File.WriteAllText(old,"invalid");SignatureLocalMigrate(dest,new[]{old});if(!SignatureLocalSnapshot(dest))throw new InvalidOperationException("Connect data overwritten");}finally{Directory.Delete(folder,true);}
 }
}
