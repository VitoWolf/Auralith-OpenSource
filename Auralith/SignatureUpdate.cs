using System.IO;
using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
partial class Wolf {
 sealed record SignatureChannel(Uri Manifest,string PublicKey);
 sealed record SignatureUpdatePackage(string Version,Uri Installer,long Size,string Hash);
 const long SignatureUpdateMax=600_000_000;
 bool signatureUpdateBusy;
 SignatureUpdatePackage? signatureUpdateAvailable;
 static Uri SignatureHttps(string raw){
  if(raw.Length>2048||!Uri.TryCreate(raw,UriKind.Absolute,out var uri)||uri.Scheme!="https"||uri.UserInfo!=""||uri.Fragment!=""||uri.Host=="")throw new InvalidDataException("URL HTTPS non valido");
  return uri;
 }
 static bool SignatureSameOrigin(Uri a,Uri b)=>a.Scheme==b.Scheme&&a.IdnHost.Equals(b.IdnHost,StringComparison.OrdinalIgnoreCase)&&a.Port==b.Port;
 SignatureChannel? SignatureChannelLoad(){
  string path=Path.Combine(AppContext.BaseDirectory,"signature-update-channel.json");if(!File.Exists(path))return null;
  if(new FileInfo(path).Length>16384)throw new InvalidDataException("Configurazione canale non valida");
  using var d=JsonDocument.Parse(File.ReadAllText(path));string pem=FS(d.RootElement,"publicKeyPem");using var rsa=RSA.Create();rsa.ImportFromPem(pem);if(rsa.KeySize<3072||pem.Contains("PRIVATE KEY",StringComparison.Ordinal))throw new InvalidDataException("Chiave canale non valida");
  return new(SignatureHttps(FS(d.RootElement,"manifest")),pem);
 }
 static SignatureUpdatePackage? SignatureVerifyManifest(byte[] bytes,SignatureChannel channel,string current){
  if(bytes.Length>65536)throw new InvalidDataException("Manifest troppo grande");
  using var envelope=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=5});
  byte[] payload=Convert.FromBase64String(FS(envelope.RootElement,"payload")),signature=Convert.FromBase64String(FS(envelope.RootElement,"signature"));
  if(payload.Length>16384)throw new InvalidDataException("Manifest non valido");
  using var rsa=RSA.Create();rsa.ImportFromPem(channel.PublicKey);if(rsa.KeySize<3072||!rsa.VerifyData(payload,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))throw new InvalidDataException("Firma manifest non valida");
  using var d=JsonDocument.Parse(payload,new JsonDocumentOptions{MaxDepth=5});var p=d.RootElement;string version=FS(p,"version"),hash=FS(p,"sha256");
  if(FS(p,"format")!="auralith-signed-update-v1"||FS(p,"edition")!="signature-preview"||!Regex.IsMatch(version,@"\A\d{1,5}\.\d{1,5}\.\d{1,5}\z")||!Version.TryParse(version,out var v)||!Version.TryParse(current,out var c)||!Regex.IsMatch(hash,@"\A[A-Fa-f0-9]{64}\z")||!p.TryGetProperty("size",out var size)||!size.TryGetInt64(out long n)||n<1024||n>SignatureUpdateMax)throw new InvalidDataException("Metadati aggiornamento non validi");
  var installer=SignatureHttps(FS(p,"url"));if(!SignatureSameOrigin(installer,channel.Manifest)||!installer.AbsolutePath.EndsWith("/AuralithSignaturePreviewSetup.exe",StringComparison.Ordinal))throw new InvalidDataException("Origine o nome installer non consentiti");
  return v>c?new(version,installer,n,hash.ToUpperInvariant()):null;
 }
 static HttpClient SignatureUpdateHttp()=>new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromSeconds(30)};
 static async Task<byte[]> SignatureReadManifest(HttpClient client,Uri uri,CancellationToken cancel){
  using var r=await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,cancel);r.EnsureSuccessStatusCode();if(r.Content.Headers.ContentLength>65536)throw new InvalidDataException("Manifest troppo grande");
  using var input=await r.Content.ReadAsStreamAsync(cancel);using var output=new MemoryStream();var b=new byte[4096];int n;while((n=await input.ReadAsync(b.AsMemory(),cancel))>0){if(output.Length+n>65536)throw new InvalidDataException("Manifest troppo grande");output.Write(b,0,n);}return output.ToArray();
 }
 static async Task SignatureDownload(HttpClient client,SignatureUpdatePackage p,string path,CancellationToken cancel){
  using var r=await client.GetAsync(p.Installer,HttpCompletionOption.ResponseHeadersRead,cancel);r.EnsureSuccessStatusCode();if(r.Content.Headers.ContentLength is long length&&length!=p.Size)throw new InvalidDataException("Dimensione installer errata");
  using var input=await r.Content.ReadAsStreamAsync(cancel);using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072,true);using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);var b=new byte[131072];long total=0;int n;while((n=await input.ReadAsync(b.AsMemory(),cancel))>0){total+=n;if(total>p.Size)throw new InvalidDataException("Dimensione installer errata");hash.AppendData(b,0,n);await output.WriteAsync(b.AsMemory(0,n),cancel);}await output.FlushAsync(cancel);if(total!=p.Size||!CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(),Convert.FromHexString(p.Hash)))throw new InvalidDataException("Verifica SHA-256 fallita");
 }
 void SignatureUpdateState(string message,bool busy=false,bool configured=true){Send(new{type="signatureUpdateState",message,busy,configured,available=signatureUpdateAvailable!=null,version=signatureUpdateAvailable?.Version??""});}
 async Task SignatureUpdateCommand(JsonElement r){
  if(signatureUpdateBusy)return;string action=FS(r,"action");if(action!="read"&&action!="check"&&action!="install")return;
  string? stage=null;bool launched=false;signatureUpdateBusy=true;
  try{
   var channel=SignatureChannelLoad();if(channel==null){signatureUpdateAvailable=null;SignatureUpdateState("Canale firmato non ancora configurato nel pacchetto.",configured:false);return;}
   if(action=="read"){SignatureUpdateState("Canale Signature firmato disponibile.");return;}
   var expected=signatureUpdateAvailable;signatureUpdateAvailable=null;SignatureUpdateState("Verifica manifest firmato…",true);
   using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(8));using var client=SignatureUpdateHttp();
   var package=SignatureVerifyManifest(await SignatureReadManifest(client,channel.Manifest,timeout.Token),channel,BuildVersion);
   signatureUpdateAvailable=package;if(package==null){SignatureUpdateState("Nessuna versione Signature più recente.");return;}
   if(action=="check"){SignatureUpdateState("Disponibile Signature "+package.Version);return;}
   if(expected!=package){SignatureUpdateState("Il manifest è cambiato: controlla nuovamente prima di installare.");return;}
   if(MessageBox.Show("Scaricare l'installer Signature "+package.Version+" dal canale firmato?","Auralith Signature",MessageBoxButton.YesNo)!=MessageBoxResult.Yes){SignatureUpdateState("Download annullato.");return;}
   stage=Path.Combine(dir,"UpdateStaging",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(stage);string file=Path.Combine(stage,"AuralithSignaturePreviewSetup.exe");SignatureUpdateState("Download e verifica integrità…",true);
   await SignatureDownload(client,package,file,timeout.Token);
   if(MessageBox.Show("Firma del manifest e SHA-256 verificati. Chiudere Auralith e avviare l'installer? La versione stabile e i dati non verranno modificati.","Auralith Signature",MessageBoxButton.YesNo)!=MessageBoxResult.Yes){SignatureUpdateState("Installazione annullata.");return;}
   var psi=new ProcessStartInfo(file){UseShellExecute=true,WorkingDirectory=stage};psi.ArgumentList.Add("-mode");psi.ArgumentList.Add("Install");psi.ArgumentList.Add("-pid");psi.ArgumentList.Add(Environment.ProcessId.ToString());psi.ArgumentList.Add("-current");psi.ArgumentList.Add(BuildVersion);
   if(Process.Start(psi)==null)throw new InvalidOperationException("Avvio installer non riuscito");launched=true;trayMode=false;Close();
  }catch(Exception ex){signatureUpdateAvailable=null;SignatureUpdateState("Aggiornamento non applicato: "+ex.Message);}
  finally{signatureUpdateBusy=false;if(!launched&&stage!=null)try{Directory.Delete(stage,true);}catch{}}
 }
 static void VerifySignatureUpdate(){
  using var rsa=RSA.Create(3072);var channel=new SignatureChannel(new Uri("https://example.com/manifest.json"),rsa.ExportRSAPublicKeyPem());
  byte[] Envelope(string edition,string version,string url,bool tamper=false){var payload=JsonSerializer.SerializeToUtf8Bytes(new{format="auralith-signed-update-v1",edition,version,url,size=4096,sha256=new string('a',64)});var signature=rsa.SignData(payload,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);if(tamper)signature[0]^=1;return JsonSerializer.SerializeToUtf8Bytes(new{payload=Convert.ToBase64String(payload),signature=Convert.ToBase64String(signature)});}
  string url="https://example.com/build/AuralithSignaturePreviewSetup.exe";if(SignatureVerifyManifest(Envelope("signature-preview","0.2.1",url),channel,"0.2.0")?.Version!="0.2.1"||SignatureVerifyManifest(Envelope("signature-preview","0.2.0",url),channel,"0.2.0")!=null)throw new InvalidOperationException("Update version policy");
  foreach(var bytes in new[]{Envelope("full","0.2.1",url),Envelope("signature-preview","0.2.1","https://other.example/AuralithSignaturePreviewSetup.exe"),Envelope("signature-preview","0.2.1",url,true)}){bool rejected=false;try{SignatureVerifyManifest(bytes,channel,"0.2.0");}catch(InvalidDataException){rejected=true;}if(!rejected)throw new InvalidOperationException("Unsafe update accepted");}
 }
}
