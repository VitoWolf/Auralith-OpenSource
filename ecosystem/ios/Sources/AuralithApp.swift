import SwiftUI
import AVFoundation
import MediaPlayer
import UniformTypeIdentifiers
import CryptoKit

@main struct AuralithApp: App {
 @StateObject private var model = LocalPlayer()
 var body: some Scene { WindowGroup { ContentView(model: model) } }
}

@MainActor final class LocalPlayer: ObservableObject {
 struct Track: Identifiable, Codable { let id: UUID; let title: String; let file: String }
 @Published var tracks: [Track] = []
 @Published var selected: Int? = nil
 @Published var playing = false
 @Published var position = 0.0
 @Published var duration = 0.0
 @Published var shuffle=false
 @Published var repeatMode=0
 @Published var sleepDeadline:Date?
 @Published var liveEnabled=false
 @Published private(set) var privateListening=false
 @Published private(set) var homeWidgetEnabled=false
 private let homeWidget=SignatureHomePublisher()
 func setHomeWidget(_ enabled:Bool){homeWidgetEnabled=enabled && !privateListening;if homeWidgetEnabled{publish()}else{homeWidget.clear()}}
 func setPrivateListening(_ enabled:Bool){privateListening=enabled;if enabled{cancelOffline();homeWidgetEnabled=false;homeWidget.clear();liveEnabled=false;live.stop();watchEnabled=false;watch.clear();MPNowPlayingInfoCenter.default().nowPlayingInfo=nil}else{publish()}}
 @Published var watchEnabled=false
 private let live=SignatureLiveActivity()
 private let watch=SignatureWatchBridge()
 private var lastSessionSave=Date.distantPast
 private var sleepTask:Task<Void,Never>?
 private var sessionURL:URL{root.appendingPathComponent("session.json")}
 private struct SavedSession:Codable{let id:UUID;let position:Double;let shuffle:Bool;let repeatMode:Int}
 @Published var message = "Importa file audio da File."
 @Published private(set) var audioQuality="Qualità audio non disponibile"
 @Published private(set) var offlineProgress:Double?=nil
 @Published private(set) var offlineMessage=""
 private var offlineTask:Task<Void,Never>?
 private var offlineRequest:UUID?
 private var qualityTask:Task<Void,Never>?
 var sourceLabel:String{guard let current=current else{return "Auralith Signature"};return streamURLs[current.id]==nil ? "Audio locale / Offline":"Streaming HTTPS"}
 private var player: AVPlayer?
 private var streamURLs:[UUID:URL]=[:]
 @Published var catalog:[AuthorizedCatalogTrack]=[]
 private var itemStatus:NSKeyValueObservation?
 private var fingerprintId:UUID?
 private var fingerprintValue:String?
 var cachedHandoffKey:String?{current?.id==fingerprintId ? fingerprintValue:nil}
 func handoffKey()async->String?{guard let track=current,streamURLs[track.id]==nil else{return nil};if fingerprintId==track.id{return fingerprintValue};let url=root.appendingPathComponent(track.file);let key=await Task.detached(priority:.utility){()->String? in do{let f=try FileHandle(forReadingFrom:url);defer{try? f.close()};var h=SHA256();var total=0;while let bytes=try f.read(upToCount:262144),!bytes.isEmpty{if Task.isCancelled{return nil};total+=bytes.count;if total>536870912{return nil};h.update(data:bytes)};guard total>0 else{return nil};return "local-sha256:"+h.finalize().map{String(format:"%02x",$0)}.joined()}catch{return nil}}.value;guard current?.id==track.id else{return nil};fingerprintId=track.id;fingerprintValue=key;return key}
 func matchingLocalFile(_ expected:String)async->UUID?{guard expected.range(of:"^local-sha256:[a-f0-9]{64}$",options:.regularExpression) != nil else{return nil};let candidates=Array(tracks.filter{streamURLs[$0.id]==nil}.prefix(50)).map{($0.id,root.appendingPathComponent($0.file))};return await Task.detached(priority:.utility){()->UUID? in var remaining=536870912;let deadline=Date().addingTimeInterval(20);for (id,url) in candidates{if remaining<=0||Date()>=deadline{break};do{let f=try FileHandle(forReadingFrom:url);defer{try? f.close()};var h=SHA256();var total=0;var complete=true;while true{if remaining<=0||Date()>=deadline{complete=false;break};guard let bytes=try f.read(upToCount:min(262144,remaining)),!bytes.isEmpty else{break};remaining-=bytes.count;total+=bytes.count;h.update(data:bytes)};if complete&&total>0&&"local-sha256:"+h.finalize().map({String(format:"%02x",$0)}).joined()==expected{return id}}catch{continue}};return nil}.value}
 func prepareHandoffFile(_ id:UUID,expected:String)->Bool{guard !playing,(player?.rate ?? 0)==0,let i=tracks.firstIndex(where:{$0.id==id}),streamURLs[id]==nil else{return false};load(i,autoplay:false);fingerprintId=id;fingerprintValue=expected;return true}
 private var observer: Any?
 private var completion: NSObjectProtocol?
 private var interruption: NSObjectProtocol?
 private var routeChange: NSObjectProtocol?
 private let root = FileManager.default.urls(for: .documentDirectory, in: .userDomainMask)[0].appendingPathComponent("AuralithLocal", isDirectory: true)
 private var library: URL { root.appendingPathComponent("library.json") }
 var current: Track? { guard let i=selected,tracks.indices.contains(i) else{return nil};return tracks[i] }
 init() {
  try? FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
  if let data=try? Data(contentsOf: library),let list=try? JSONDecoder().decode([Track].self,from:data){ tracks=list.filter{FileManager.default.fileExists(atPath:root.appendingPathComponent($0.file).path)} }
  if let raw=try? Data(contentsOf:sessionURL),let saved=try? JSONDecoder().decode(SavedSession.self,from:raw),let i=tracks.firstIndex(where:{$0.id==saved.id}),saved.position.isFinite,saved.position>=0,saved.position<=86400{shuffle=saved.shuffle;repeatMode=max(0,min(saved.repeatMode,2));load(i,autoplay:false,start:saved.position)}
  homeWidget.clear()
  live.endPrevious()
  watch.configure{[weak self] action in guard let self=self,self.watchEnabled,self.current != nil else{return false};return self.applyRemote(action,value:nil)}
  let commands=MPRemoteCommandCenter.shared()
  commands.playCommand.addTarget{[weak self] _ in Task{@MainActor in self?.resume()};return .success}
  commands.pauseCommand.addTarget{[weak self] _ in Task{@MainActor in self?.pause()};return .success}
  commands.togglePlayPauseCommand.addTarget{[weak self] _ in Task{@MainActor in self?.toggle()};return .success}
  commands.nextTrackCommand.addTarget{[weak self] _ in Task{@MainActor in self?.next()};return .success}
  commands.previousTrackCommand.addTarget{[weak self] _ in Task{@MainActor in self?.previous()};return .success}
  commands.changePlaybackPositionCommand.addTarget{[weak self] event in guard let e=event as? MPChangePlaybackPositionCommandEvent else{return .commandFailed};Task{@MainActor in self?.seek(e.positionTime)};return .success}
  interruption=NotificationCenter.default.addObserver(forName:AVAudioSession.interruptionNotification,object:nil,queue:.main){[weak self] n in if let raw=n.userInfo?[AVAudioSessionInterruptionTypeKey] as? UInt,raw==AVAudioSession.InterruptionType.began.rawValue{Task{@MainActor in self?.pause()}}}
  routeChange=NotificationCenter.default.addObserver(forName:AVAudioSession.routeChangeNotification,object:nil,queue:.main){[weak self] n in if let raw=n.userInfo?[AVAudioSessionRouteChangeReasonKey] as? UInt,raw==AVAudioSession.RouteChangeReason.oldDeviceUnavailable.rawValue{Task{@MainActor in self?.pause()}}}
 }
 func importFiles(_ urls:[URL]) {
  var added=0
  for url in urls { let scoped=url.startAccessingSecurityScopedResource();defer{if scoped{url.stopAccessingSecurityScopedResource()}};do{let id=UUID();let ext=url.pathExtension;let file=id.uuidString+(ext.isEmpty ? "" : "."+ext);try FileManager.default.copyItem(at:url,to:root.appendingPathComponent(file));tracks.append(Track(id:id,title:url.deletingPathExtension().lastPathComponent,file:file));added+=1}catch{message=error.localizedDescription} }
  do{try JSONEncoder().encode(tracks.filter{streamURLs[$0.id]==nil}).write(to:library,options:.atomic);message="Importati \(added) file."}catch{message=error.localizedDescription}
  if selected==nil && !tracks.isEmpty { load(0,autoplay:false) }
 }
 private func cleanup(){qualityTask?.cancel();qualityTask=nil;itemStatus?.invalidate();itemStatus=nil;if let observer=observer{player?.removeTimeObserver(observer)};observer=nil;if let completion=completion{NotificationCenter.default.removeObserver(completion)};completion=nil;player?.pause()}
 func load(_ i:Int,autoplay:Bool=true,start:Double=0){guard tracks.indices.contains(i) else{return};cleanup();fingerprintId=nil;fingerprintValue=nil;selected=i;position=0;duration=0;playing=false;let url=streamURLs[tracks[i].id] ?? root.appendingPathComponent(tracks[i].file);let item=AVPlayerItem(url:url);audioQuality="Analisi formato audio…";let selectedID=tracks[i].id;qualityTask=Task{[weak self] in let quality=await SignatureOfflineAudio.quality(item.asset);guard !Task.isCancelled,let self=self,self.current?.id==selectedID else{return};self.audioQuality=quality};itemStatus=item.observe(\.status,options:[.new]){[weak self] item,_ in if item.status == .failed{Task{@MainActor in self?.message=item.error?.localizedDescription ?? "Riproduzione non riuscita";self?.pause()}}};let p=AVPlayer(playerItem:item);player=p;position=max(0,min(start,86400));if position>0{p.seek(to:CMTime(seconds:position,preferredTimescale:600))}
  observer=p.addPeriodicTimeObserver(forInterval:CMTime(seconds:0.5,preferredTimescale:600),queue:.main){[weak self] t in Task{@MainActor in guard let self=self else{return};self.position=t.seconds.isFinite ? max(0,t.seconds):0;let d=self.player?.currentItem?.duration.seconds ?? 0;self.duration=d.isFinite ? max(0,d):0;self.playing=self.player?.rate != 0;self.checkSleep();self.saveSession();self.publish()}}
  completion=NotificationCenter.default.addObserver(forName:.AVPlayerItemDidPlayToEndTime,object:item,queue:.main){[weak self] _ in Task{@MainActor in self?.next(end:true)}}
  publish();saveSession(force:true);if autoplay{resume()}
 }
 func resume(){if player==nil,!tracks.isEmpty{load(0,autoplay:false)};guard let player=player else{return};do{try AVAudioSession.sharedInstance().setCategory(.playback,mode:.default);try AVAudioSession.sharedInstance().setActive(true);if duration>0 && position>=duration-0.1{seek(0)};player.play();playing=true;publish()}catch{message=error.localizedDescription}}
 func pause(){player?.pause();playing=false;publish();saveSession(force:true)}
 func toggle(){playing ? pause():resume()}
 func seek(_ value:Double){guard value.isFinite else{return};let target=max(0,min(value,duration));player?.seek(to:CMTime(seconds:target,preferredTimescale:600));position=target;publish();saveSession(force:true)}
 func next(end:Bool=false){guard let i=selected else{return};if end && repeatMode==1{seek(0);resume();return};if shuffle && tracks.count>1{if let n=tracks.indices.filter({$0 != i}).randomElement(){load(n);return}};if tracks.indices.contains(i+1){load(i+1)}else if repeatMode==2 && !tracks.isEmpty{load(0)}else if end{pause();seek(0)}}
 func openStream(_ raw:String){guard let parts=URLComponents(string:raw.trimmingCharacters(in:.whitespacesAndNewlines)),parts.scheme?.lowercased()=="https",let host=parts.host,!host.isEmpty,parts.user==nil,parts.password==nil,parts.fragment==nil,let url=parts.url,url.absoluteString.count<=4096 else{message="Inserisci un URL HTTPS audio valido";return};replaceStreams([(UUID(),"Streaming HTTPS · "+host,url)],index:0);message="Sorgente HTTPS temporanea"}
 func replaceStreams(_ items:[(UUID,String,URL)],index:Int){guard items.indices.contains(index) else{return};cleanup();let locals=tracks.filter{streamURLs[$0.id]==nil};tracks=locals;streamURLs=[:];for item in items{streamURLs[item.0]=item.2;tracks.append(Track(id:item.0,title:item.1,file:""))};load(locals.count+index)}
 func cancelOffline(){
  offlineTask?.cancel()
  offlineRequest=nil
  offlineTask=nil
  if offlineProgress != nil{offlineProgress=nil;offlineMessage="Download annullato"}
 }
 func downloadCatalog(_ track:AuthorizedCatalogTrack){
  guard !privateListening,offlineTask==nil else{return}
  let id=UUID()
  let destination=root
  offlineRequest=id
  offlineProgress=0
  offlineMessage="Preparazione download…"
  offlineTask=Task{[weak self] in
   do{
    let filename=try await SignatureOfflineAudio.save(track.originalURL ?? track.url,root:destination,id:id){[weak self] received,total in
     Task{@MainActor in
      guard let self=self,self.offlineRequest==id else{return}
      self.offlineProgress=total>0 ? min(1,Double(received)/Double(total)):0
      self.offlineMessage=String(format:"%.1f MB scaricati",Double(received)/1048576)
     }
    }
    guard let self=self,!Task.isCancelled,self.offlineRequest==id,!self.privateListening else{
     try? FileManager.default.removeItem(at:destination.appendingPathComponent(filename));return
    }
    let entry=Track(id:id,title:track.title+" · "+track.artist,file:filename)
    do{
     let local=self.tracks.filter{self.streamURLs[$0.id]==nil}+[entry]
     try JSONEncoder().encode(local).write(to:self.library,options:.atomic)
     self.tracks.append(entry)
     self.offlineMessage="Brano disponibile offline"
     if self.selected==nil{self.load(0,autoplay:false)}
    }catch{
     try? FileManager.default.removeItem(at:destination.appendingPathComponent(filename))
     self.offlineMessage="Impossibile salvare la libreria"
    }
    self.offlineProgress=nil;self.offlineTask=nil;self.offlineRequest=nil
   }catch{
    guard let self=self,self.offlineRequest==id else{return}
    self.offlineProgress=nil;self.offlineTask=nil;self.offlineRequest=nil
    self.offlineMessage=Task.isCancelled ? "Download annullato":"Download non riuscito: verifica formato, spazio e autorizzazione della sorgente"
   }
  }
 }
 func importCatalog(_ url:URL){let scoped=url.startAccessingSecurityScopedResource();defer{if scoped{url.stopAccessingSecurityScopedResource()}};do{let f=try FileHandle(forReadingFrom:url);defer{try? f.close()};let data=try f.read(upToCount:1048577) ?? Data();catalog=try AuthorizedCatalog.parse(data);message="Catalogo temporaneo: \(catalog.count) brani"}catch{message="Catalogo: "+error.localizedDescription}}
 func playCatalog(_ items:[AuthorizedCatalogTrack],index:Int){replaceStreams(items.map{(UUID(),$0.title+" · "+$0.artist,$0.url)},index:index)}
 func retry(){guard let i=selected else{return};let p=position;load(i,autoplay:true,start:p)}
 func toggleShuffle(){shuffle.toggle();saveSession(force:true)}
 func cycleRepeat(){repeatMode=(repeatMode+1)%3;saveSession(force:true)}
 func saveSession(force:Bool=false){guard !privateListening,let track=current,streamURLs[track.id]==nil,position.isFinite,force || Date().timeIntervalSince(lastSessionSave)>=5 else{return};lastSessionSave=Date();do{try JSONEncoder().encode(SavedSession(id:track.id,position:max(0,min(position,86400)),shuffle:shuffle,repeatMode:repeatMode)).write(to:sessionURL,options:.atomic)}catch{message="Sessione non salvata: "+error.localizedDescription}}
 func setSleep(_ minutes:Int){sleepTask?.cancel();sleepDeadline=nil;guard minutes>0 else{return};sleepDeadline=Date().addingTimeInterval(Double(minutes*60));sleepTask=Task{[weak self] in do{try await Task.sleep(nanoseconds:UInt64(minutes)*60_000_000_000)}catch{return};self?.checkSleep()}}
 private func checkSleep(){if let end=sleepDeadline,Date()>=end{sleepDeadline=nil;sleepTask?.cancel();sleepTask=nil;pause()}}
 func previous(){guard let i=selected else{return};if position>3||i==0{seek(0)}else{load(i-1)}}
 var remoteVolume:Double{Double(player?.volume ?? 1)}
 func applyRemote(_ action:String,value:Double?)->Bool{guard current != nil else{return false};switch action{case "play":resume();case "pause":pause();case "next":guard let i=selected,tracks.indices.contains(i+1)else{return false};next();case "previous":previous();case "seek":guard let value=value,value.isFinite else{return false};seek(value);case "volume":guard let value=value,value.isFinite,let player=player else{return false};player.volume=Float(max(0,min(value,1)));default:return false};return true}
 func toggleLive(){guard !privateListening else{message="Live Activity non disponibile in ascolto privato";return};if liveEnabled{liveEnabled=false;live.stop();return};guard let track=current else{message="Carica un brano prima di avviare Live Activity";return};do{try live.start(state:SignatureLiveAttributes.ContentState(title:track.title,playing:playing,position:position,duration:duration));liveEnabled=true;message="Live Activity avviata"}catch{message="Live Activity: "+error.localizedDescription}}
 func setWatchEnabled(_ enabled:Bool){watchEnabled=enabled && !privateListening;if watchEnabled{publish()}else{watch.clear()}}
 private func publish(){if privateListening{MPNowPlayingInfoCenter.default().nowPlayingInfo=nil;return};guard let track=current else{return};if homeWidgetEnabled{homeWidget.publish(title:track.title,playing:playing)};if liveEnabled{live.publish(state:SignatureLiveAttributes.ContentState(title:track.title,playing:playing,position:position,duration:duration));if !live.active{liveEnabled=false}};if watchEnabled{watch.publish(title:track.title,playing:playing,position:position,duration:duration)};MPNowPlayingInfoCenter.default().nowPlayingInfo=[MPMediaItemPropertyTitle:track.title,MPMediaItemPropertyArtist:"Auralith · "+sourceLabel,MPMediaItemPropertyPlaybackDuration:duration,MPNowPlayingInfoPropertyElapsedPlaybackTime:position,MPNowPlayingInfoPropertyPlaybackRate:playing ? 1.0:0.0]}
}

struct ContentView: View {
 @ObservedObject var model: LocalPlayer
 @State private var importing=false
 @State private var connecting=false
 @State private var compact=false
 @State private var showStream=false
 @State private var catalogImport=false
 @State private var catalogOpen=false
 @State private var musicHubOpen=false
 @State private var streamInput=""
 @Environment(\.scenePhase) private var phase
 @State private var scrubbing=false
 @State private var scrub=0.0
 private func format(_ seconds:Double)->String{let s=Int(max(0,seconds));return String(format:"%d:%02d",s/60,s%60)}
 var body: some View {
  ScrollView {
   VStack(alignment:.leading,spacing:22){
    VStack(alignment:.leading,spacing:4){Text("Auralith").font(.largeTitle.bold());Text("Mobile · Native preview").foregroundStyle(.secondary)}
    VStack(alignment:.leading,spacing:16){
     Text("NOW PLAYING").font(.caption.weight(.semibold)).foregroundStyle(.secondary)
     ZStack{RoundedRectangle(cornerRadius:24).fill(LinearGradient(colors:[.indigo,.purple,.pink.opacity(0.7)],startPoint:.topLeading,endPoint:.bottomTrailing));Image(systemName:"waveform").font(.system(size:70,weight:.light)).foregroundStyle(.white)}.frame(height:190)
     Text(model.current?.title ?? "Nessun brano").font(.title2.bold()).lineLimit(2)
     Text(model.sourceLabel).foregroundStyle(.secondary)
     Text(model.audioQuality).font(.caption.monospaced()).foregroundStyle(.secondary)
     Slider(value:Binding(get:{scrubbing ? scrub:model.position},set:{scrub=$0}),in:0...max(model.duration,1),onEditingChanged:{editing in if editing{scrub=model.position;scrubbing=true}else{model.seek(scrub);scrubbing=false}})
     HStack{Text(format(model.position));Spacer();Text(format(model.duration))}.font(.caption).foregroundStyle(.secondary)
     HStack(spacing:32){Spacer();Button(action:{model.previous()}){Image(systemName:"backward.fill").font(.title)};Button(action:{model.toggle()}){Image(systemName:model.playing ? "pause.circle.fill":"play.circle.fill").font(.system(size:compact ? 86:62))};Button(action:{model.next()}){Image(systemName:"forward.fill").font(.title)};Spacer()}.buttonStyle(.plain)
     HStack{Button(model.shuffle ? "Shuffle ✓":"Shuffle"){model.toggleShuffle()};Spacer();Button(["Repeat off","Repeat 1","Repeat tutti"][model.repeatMode]){model.cycleRepeat()}}.buttonStyle(.bordered)
     Menu{ForEach([0,10,30,60,90],id:\.self){n in Button(n==0 ? "Disattiva":"\(n) minuti"){model.setSleep(n)}}}label:{Label(model.sleepDeadline==nil ? "Sleep Timer":"Timer attivo",systemImage:"timer")}.buttonStyle(.bordered)
     if let end=model.sleepDeadline{Text(end,style:.timer).font(.caption.monospacedDigit())}
    }.padding(20).background(.ultraThinMaterial,in:RoundedRectangle(cornerRadius:28))
    Button{importing=true}label:{Label("Importa file audio",systemImage:"folder.badge.plus").frame(maxWidth:.infinity)}.buttonStyle(.borderedProminent).tint(.indigo)
    Button{showStream=true}label:{Label("Apri sorgente HTTPS autorizzata",systemImage:"link").frame(maxWidth:.infinity)}.buttonStyle(.bordered)
    Button("Importa catalogo musicale JSON"){catalogImport=true}.buttonStyle(.bordered)
    Button("Esplora catalogo autorizzato"){catalogOpen=true}.buttonStyle(.bordered)
    Button{musicHubOpen=true}label:{Label("Music Hub · Server personale",systemImage:"magnifyingglass").frame(maxWidth:.infinity)}.buttonStyle(.borderedProminent).tint(.indigo).disabled(model.privateListening)
    if let progress=model.offlineProgress{ProgressView(value:progress);Button("Annulla download",role:.cancel){model.cancelOffline()}.buttonStyle(.bordered)}
    if !model.offlineMessage.isEmpty{Text(model.offlineMessage).font(.caption).foregroundStyle(.secondary)}
    Button("Riprova riproduzione"){model.retry()}.buttonStyle(.bordered)
    Button(model.liveEnabled ? "Termina Live Activity":"Avvia Live Activity"){model.toggleLive()}.buttonStyle(.bordered)
    Toggle("Consenti telecomando Apple Watch",isOn:Binding(get:{model.watchEnabled},set:{model.setWatchEnabled($0)})).disabled(model.privateListening)
    Toggle("Mostra brano nel widget Home iOS",isOn:Binding(get:{model.homeWidgetEnabled},set:{model.setHomeWidget($0)})).disabled(model.privateListening)
    Text("Widget solo informativo: toccalo per aprire il player. iOS decide i tempi di aggiornamento.").font(.caption).foregroundStyle(.secondary)
    Toggle("Ascolto privato (sessione corrente)",isOn:Binding(get:{model.privateListening},set:{model.setPrivateListening($0)}))
    if model.privateListening{Text("Sessione non salvata, Connect non condivide il player, Live Activity e Watch disattivati. Non rende anonime le richieste al provider audio.").font(.caption).foregroundStyle(.secondary)}
    Toggle("Modalità Gym / Auto",isOn:$compact)
    if !compact{
    Text("Coda locale").font(.title2.bold())
    ForEach(Array(model.tracks.enumerated()),id:\.element.id){i,track in Button{model.load(i)}label:{HStack{Image(systemName:model.selected==i ? "waveform":"music.note");Text(track.title).lineLimit(1);Spacer();Image(systemName:"play.fill").font(.caption)}.padding(12).background(.thinMaterial,in:RoundedRectangle(cornerRadius:14))}.buttonStyle(.plain)}
    }
    Text(model.message).font(.footnote).foregroundStyle(.secondary)
    Button{connecting=true}label:{Label("Auralith Connect",systemImage:"desktopcomputer.and.iphone").frame(maxWidth:.infinity)}.buttonStyle(.bordered)
    Text("File locali, catalogo HTTPS autorizzato e Connect. Il catalogo dei servizi commerciali è ancora in sviluppo.").font(.caption).foregroundStyle(.secondary)
   }.padding(22)
  }.background(LinearGradient(colors:[Color(red:0.14,green:0.12,blue:0.24),.black],startPoint:.topLeading,endPoint:.bottomTrailing).ignoresSafeArea()).preferredColorScheme(.dark)
  .alert("Streaming diretto",isPresented:$showStream){TextField("https://…/audio.mp3",text:$streamInput).textInputAutocapitalization(.never).keyboardType(.URL);Button("Riproduci"){model.openStream(streamInput);streamInput=""};Button("Annulla",role:.cancel){streamInput=""}}message:{Text("Usa un URL audio che hai il diritto di riprodurre. La sorgente non viene salvata.")}
  .onChange(of:phase){_,value in if value != .active{model.saveSession(force:true)}}
  .sheet(isPresented:$connecting){ConnectView(local:model)}
  .sheet(isPresented:$catalogOpen){AuthorizedCatalogView(model:model)}
  .sheet(isPresented:$musicHubOpen){SignatureMusicServerView(model:model)}
  .fileImporter(isPresented:$catalogImport,allowedContentTypes:[.json]){result in switch result{case .success(let url):model.importCatalog(url);case .failure(let error):model.message=error.localizedDescription}}
  .fileImporter(isPresented:$importing,allowedContentTypes:[.audio],allowsMultipleSelection:true){result in switch result{case .success(let urls):model.importFiles(urls);case .failure(let error):model.message=error.localizedDescription}}
 }
}
