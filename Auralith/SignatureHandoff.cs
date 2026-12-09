using System.IO;
using System.Security.Cryptography;

partial class Wolf {
 string signatureMediaPath="",signatureMediaKey="";
 int signatureMediaGeneration;
 bool signatureHashBusy;
 void SignatureResetMediaKey(string path){signatureMediaPath=path;signatureMediaKey="";signatureMediaGeneration++;signatureHashBusy=false;}
 async Task SignatureFingerprint(){
  if(localTrack==null||signatureHashBusy||signatureMediaKey!=""||string.IsNullOrEmpty(signatureMediaPath))return;
  int generation=signatureMediaGeneration;string path=signatureMediaPath;signatureHashBusy=true;
  try{
   string result=await Task.Run(async()=>{using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite,262144,FileOptions.Asynchronous|FileOptions.SequentialScan);if(f.Length<=0||f.Length>536870912)return "";return "local-sha256:"+Convert.ToHexString(await SHA256.HashDataAsync(f)).ToLowerInvariant();});
   if(generation==signatureMediaGeneration&&localTrack!=null)signatureMediaKey=result;
  }catch(Exception ex){Log("local fingerprint",ex);}
  finally{if(generation==signatureMediaGeneration)signatureHashBusy=false;}
 }
}
