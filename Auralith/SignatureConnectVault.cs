using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

partial class Wolf {
 string SignatureVaultPath=>Path.Combine(dir,"connect-credentials.dpapi");
 static byte[] SignatureVaultEntropy=>Encoding.UTF8.GetBytes("Auralith.Signature.Connect.v1");
 static byte[] ProtectSignatureVault(byte[] data)=>ProtectedData.Protect(data,SignatureVaultEntropy,DataProtectionScope.CurrentUser);
 static byte[] UnprotectSignatureVault(byte[] data)=>ProtectedData.Unprotect(data,SignatureVaultEntropy,DataProtectionScope.CurrentUser);
 static JsonElement ValidateSignatureConfig(JsonElement value){
  if(value.ValueKind!=JsonValueKind.Object)throw new InvalidOperationException("Credenziali non valide");
  string address=value.GetProperty("base").GetString()??"",deviceId=value.GetProperty("deviceId").GetString()??"",token=value.GetProperty("token").GetString()??"";
  if(!Uri.TryCreate(address,UriKind.Absolute,out var uri)||!string.IsNullOrEmpty(uri.UserInfo)||!string.IsNullOrEmpty(uri.Query)||!string.IsNullOrEmpty(uri.Fragment)||uri.AbsolutePath!="/"||(uri.Scheme!="https"&&!(uri.Scheme=="http"&&uri.IsLoopback))||!Guid.TryParse(deviceId,out _)||!Regex.IsMatch(token,@"^[A-Za-z0-9_-]{43}$"))throw new InvalidOperationException("Credenziali non valide");
  return JsonSerializer.SerializeToElement(new{@base=uri.GetLeftPart(UriPartial.Authority),deviceId,token});
 }
 bool SignatureConnectVaultCommand(string command,JsonElement value){
  if(command!="signatureConnectVault")return false;
  int request=value.TryGetProperty("request",out var r)&&r.TryGetInt32(out int n)?n:0;
  try{
   string action=value.GetProperty("action").GetString()??"";JsonElement? config=null;
   if(action=="load"){if(File.Exists(SignatureVaultPath)){if(new FileInfo(SignatureVaultPath).Length>32768)throw new InvalidOperationException("Archivio credenziali troppo grande");var clear=UnprotectSignatureVault(File.ReadAllBytes(SignatureVaultPath));try{using var doc=JsonDocument.Parse(clear);config=ValidateSignatureConfig(doc.RootElement);}finally{CryptographicOperations.ZeroMemory(clear);}}}
   else if(action=="save"){var validated=ValidateSignatureConfig(value.GetProperty("config"));Directory.CreateDirectory(dir);var bytes=JsonSerializer.SerializeToUtf8Bytes(validated);var tmp=SignatureVaultPath+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllBytes(tmp,ProtectSignatureVault(bytes));File.Move(tmp,SignatureVaultPath,true);}finally{CryptographicOperations.ZeroMemory(bytes);if(File.Exists(tmp))File.Delete(tmp);}}
   else if(action=="clear")File.Delete(SignatureVaultPath);
   else throw new InvalidOperationException("Comando credenziali non valido");
   Send(new{type="signatureConnectVault",request,ok=true,config});
  }catch(Exception){Send(new{type="signatureConnectVault",request,ok=false,error="Archivio credenziali Windows non disponibile o non valido"});}
  return true;
 }
 static void VerifySignatureVault(){
  byte[] sample=Encoding.UTF8.GetBytes("Auralith vault test");byte[] encrypted=ProtectSignatureVault(sample);if(encrypted.SequenceEqual(sample)||!UnprotectSignatureVault(encrypted).SequenceEqual(sample))throw new InvalidOperationException("DPAPI vault test failed");
  var cfg=ValidateSignatureConfig(JsonSerializer.SerializeToElement(new{@base="https://example.com",deviceId=Guid.NewGuid().ToString(),token=new string('a',43)}));if(cfg.GetProperty("base").GetString()!="https://example.com")throw new InvalidOperationException("Vault config test failed");
  bool rejected=false;try{ValidateSignatureConfig(JsonSerializer.SerializeToElement(new{@base="http://example.com",deviceId=Guid.NewGuid().ToString(),token=new string('a',43)}));}catch(InvalidOperationException){rejected=true;}if(!rejected)throw new InvalidOperationException("Vault insecure address accepted");
 }
}
