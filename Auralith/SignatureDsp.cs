using System.IO;
using System.Threading;
partial class Wolf {
 CancellationTokenSource? signatureAnalysis;
 static (string Name,float[] Gains) SignatureGenrePreset(string? genre){
  var g=(genre??"").ToLowerInvariant();
  if(g.Contains("hip hop")||g.Contains("hip-hop")||g.Contains("rap")||g.Contains("trap"))return ("Hip-hop",new float[]{2,2,1,0,-1,0,0,1,1,0});
  if(g.Contains("rock")||g.Contains("metal"))return ("Rock",new float[]{1,1,0,-1,-1,0,1,2,1,0});
  if(g.Contains("electronic")||g.Contains("dance")||g.Contains("house")||g.Contains("techno"))return ("Electronic",new float[]{2,1,0,-1,0,0,0,1,2,1});
  if(g.Contains("jazz")||g.Contains("classical")||g.Contains("acoustic"))return ("Acoustic",new float[]{0,0,-1,0,1,1,0,0,1,0});
  if(g.Contains("pop")||g.Contains("r&b"))return ("Pop / R&B",new float[]{1,1,0,-1,0,1,1,0,1,0});
  return ("Flat",new float[10]);
 }
 float[] SignatureEffectiveEq(FusionTrack track)=>fusionState.adaptiveEq?SignatureGenrePreset(track.genre).Gains:fusionState.eq;
 void SignatureApplyLocalEq(){if(localTrack!=null)localEq?.Configure(SignatureEffectiveEq(localTrack),fusionState.eqEnabled||fusionState.adaptiveEq,FusionGain(localTrack.id));}
 void SignatureCancelAnalysis(){var old=signatureAnalysis;signatureAnalysis=null;old?.Cancel();}
 void SignatureStartAnalysis(FusionTrack track,string path){
  SignatureCancelAnalysis();
  if(!fusionState.autoAnalyze||!fusionState.normalize||fusionState.levels.ContainsKey(track.id)||track.duration<=0||track.duration>600)return;
  try{if(new FileInfo(path).Length>134217728)return;}catch{return;}
  var cancel=new CancellationTokenSource();signatureAnalysis=cancel;_=SignatureAnalyzeAsync(track,path,cancel);
 }
 async Task SignatureAnalyzeAsync(FusionTrack track,string path,CancellationTokenSource cancel){
  try{
   var result=await Task.Run(()=>FusionAnalyze(path,cancel.Token),cancel.Token);
   if(cancel.IsCancellationRequested||signatureAnalysis!=cancel||localTrack?.id!=track.id||!fusionState.autoAnalyze||!fusionState.normalize)return;
   if(fusionState.levels.ContainsKey(track.id))return;
   fusionState.levels[track.id]=result;SignatureApplyLocalEq();FusionSave();FusionSend("Smart Loudness · analisi RMS completata");
  }catch(OperationCanceledException){}catch(Exception ex){Log("smart loudness",ex);}
  finally{if(signatureAnalysis==cancel)signatureAnalysis=null;cancel.Dispose();}
 }
 static void VerifySignatureDsp(){
  var hip=SignatureGenrePreset("Hip-Hop");var unknown=SignatureGenrePreset("Unknown");
  if(hip.Name!="Hip-hop"||hip.Gains.Length!=10||hip.Gains.Any(x=>Math.Abs(x)>3)||unknown.Gains.Any(x=>x!=0)||SignatureGenrePreset(null).Name!="Flat")throw new InvalidOperationException("Adaptive EQ preset test failed");
 }
}
