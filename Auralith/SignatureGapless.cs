using System.IO;
using NAudio.Wave;
partial class Wolf {
 sealed record SignatureGaplessSlot(ISampleProvider Source,AudioFileReader? Reader,FusionEq? Eq,FusionTrack? Track,int Index,string Path);
 sealed class SignatureGaplessPipe:ISampleProvider {
  readonly object gate=new();
  SignatureGaplessSlot current;
  SignatureGaplessSlot? next,retired;
  bool ended;
  public WaveFormat WaveFormat{get;}
  public SignatureGaplessPipe(SignatureGaplessSlot first){current=first;WaveFormat=first.Source.WaveFormat;}
  public bool Stage(SignatureGaplessSlot slot,float volume){lock(gate){var f=slot.Source.WaveFormat;if(ended||next!=null||retired!=null||f.SampleRate!=WaveFormat.SampleRate||f.Channels!=WaveFormat.Channels||f.BitsPerSample!=WaveFormat.BitsPerSample)return false;if(slot.Reader!=null)slot.Reader.Volume=volume;next=slot;return true;}}
  public (SignatureGaplessSlot? Old,SignatureGaplessSlot Current,SignatureGaplessSlot? Removed) Drain(bool clear){lock(gate){var old=retired;retired=null;var removed=clear?next:null;if(clear)next=null;return(old,current,removed);}}
  public void SetVolume(float volume){lock(gate){if(current.Reader!=null)current.Reader.Volume=volume;if(next?.Reader!=null)next.Reader.Volume=volume;}}
  public void DisposeExcept(AudioFileReader? keep){lock(gate){foreach(var slot in new[]{current,next,retired})if(slot?.Reader is {} r&&!ReferenceEquals(r,keep)){try{r.Dispose();}catch{}}next=retired=null;ended=true;}}
  public int Read(float[] buffer,int offset,int count){lock(gate){int total=0;while(total<count){int n=current.Source.Read(buffer,offset+total,count-total);if(n>0){total+=n;continue;}if(next==null||retired!=null){ended=true;break;}retired=current;current=next;next=null;}return total;}}
 }
 SignatureGaplessPipe? signatureGapless;
 int signatureGaplessEpoch;
 bool signatureGaplessLoading;
 string signatureGaplessAttempt="";
 bool SignatureGaplessEligible()=>fusionState.gapless&&!fusionState.exclusive&&fusionState.crossfadeSeconds==0&&!fusionState.shuffle&&fusionState.repeat==0&&Math.Abs(fusionState.speed-1)<.001&&fusionState.pitch==0&&!fusionState.eqEnabled&&!fusionState.adaptiveEq&&!fusionState.normalize&&!fusionState.dsp.compressor&&!fusionState.dsp.limiter&&fusionState.dsp.preamp==0&&fusionState.dsp.filters.Count==0;
 void SignatureDisposeGapless(){signatureGaplessEpoch++;signatureGaplessAttempt="";var pipe=signatureGapless;signatureGapless=null;pipe?.DisposeExcept(localReader);}
 void SignatureGaplessSync(bool clear=false){
  if(clear){signatureGaplessEpoch++;signatureGaplessAttempt="";}
  if(signatureGapless is not {} pipe)return;
  var change=pipe.Drain(clear);
  try{change.Removed?.Reader?.Dispose();}catch{}
  if(change.Old==null)return;
  var next=change.Current;
  if(next.Reader==null||next.Eq==null||next.Track==null)return;
  try{change.Old.Reader?.Dispose();}catch{}
  SignatureCancelAnalysis();signatureGaplessAttempt="";signatureQueueUndo=null;
  localTrack=next.Track;localReader=next.Reader;localEq=next.Eq;fusionIndex=next.Index;SignatureResetMediaKey(next.Path);
  localArt=FusionArt(next.Path);key="";art="";lyrics="";
  if(!signaturePrivate)fusionState.plays[next.Track.id]=fusionState.plays.GetValueOrDefault(next.Track.id)+1;
  try{FusionSave();}catch(Exception ex){Log("gapless save",ex);}
  FusionTransport();FusionSend("Gapless · transizione sullo stesso output");
 }
 void SignatureGaplessPrepare(){
  if(signatureGapless is not {} pipe||signatureGaplessLoading||!SignatureGaplessEligible()||fusionBusy||localReader==null||localTrack==null||localOut?.PlaybackState!=PlaybackState.Playing||fusionIndex<0||fusionIndex+1>=fusionState.queue.Count)return;
  if(localReader.TotalTime.TotalSeconds-localReader.CurrentTime.TotalSeconds>20)return;
  int index=fusionIndex+1;string id=fusionState.queue[index];string attempt=localTrack.id+"|"+fusionIndex+"|"+id;
  if(signatureGaplessAttempt==attempt)return;
  var track=fusionState.tracks.FirstOrDefault(x=>x.id==id);if(track==null)return;
  signatureGaplessAttempt=attempt;signatureGaplessLoading=true;int epoch=signatureGaplessEpoch;_=SignatureGaplessPrepareAsync(pipe,track,index,epoch);
 }
 async Task SignatureGaplessPrepareAsync(SignatureGaplessPipe pipe,FusionTrack track,int index,int epoch){
  SignatureGaplessSlot? slot=null;
  try{
   slot=await Task.Run(()=>{string path=FusionResolve(track);var reader=new AudioFileReader(path);try{var eq=new FusionEq(reader,new float[10],false,1);return new SignatureGaplessSlot(eq,reader,eq,track,index,path);}catch{reader.Dispose();throw;}});
   if(signatureGapless!=pipe||signatureGaplessEpoch!=epoch||!SignatureGaplessEligible()||fusionIndex+1!=index||index>=fusionState.queue.Count||fusionState.queue[index]!=track.id)return;
   if(pipe.Stage(slot,fusionState.muted?0:(float)SignatureClampVolume(fusionState.volume,fusionState.volumeCap)))slot=null;
  }catch(Exception ex){Log("gapless preload",ex);}
  finally{try{slot?.Reader?.Dispose();}catch{}signatureGaplessLoading=false;}
 }
 sealed class SignatureTestSamples:ISampleProvider{
  readonly float[] samples;int index;
  public WaveFormat WaveFormat{get;}
  public SignatureTestSamples(float[] values,int sampleRate=48000){samples=values;WaveFormat=NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(sampleRate,1);}
  public int Read(float[] b,int offset,int count){int n=Math.Min(count,samples.Length-index);Array.Copy(samples,index,b,offset,n);index+=n;return n;}
 }
 static void VerifySignatureGapless(){
  var first=new SignatureGaplessSlot(new SignatureTestSamples(new[]{.1f,.2f,.3f}),null,null,null,0,"");
  var second=new SignatureGaplessSlot(new SignatureTestSamples(new[]{.4f,.5f,.6f}),null,null,null,1,"");
  var wrong=second with{Source=new SignatureTestSamples(new[]{.7f},44100)};
  var pipe=new SignatureGaplessPipe(first);if(pipe.Stage(wrong,1)||!pipe.Stage(second,1))throw new InvalidOperationException("Gapless format guard");
  var data=new float[6];if(pipe.Read(data,0,6)!=6||!data.SequenceEqual(new[]{.1f,.2f,.3f,.4f,.5f,.6f}))throw new InvalidOperationException("Gapless sample boundary");
  var transition=pipe.Drain(false);if(transition.Old!=first||transition.Current!=second||pipe.Read(data,0,6)!=0)throw new InvalidOperationException("Gapless transition bookkeeping");
 }
}
