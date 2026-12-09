import SwiftUI
import Foundation
import Security

private struct ConnectConfig: Codable, Equatable { let base:String;let deviceId:String;let token:String }
private struct RemoteState: Decodable { let title:String;let artist:String;let playing:Bool;let position:Double;let duration:Double;let volume:Double?;let mediaKey:String? }
private struct RemoteDevice: Decodable, Identifiable { let id:String;let name:String;let online:Bool;let state:RemoteState? }
private struct RemoteResult: Decodable { let id:String;let status:String }
private struct IncomingCommand: Decodable { let id:String;let action:String;let value:Double?;let expectedKey:String? }
private struct IncomingBatch: Decodable { let commands:[IncomingCommand] }
private struct HandoffInfo: Decodable {let id:String;let source:String;let target:String;let status:String;let reason:String}
private struct DeviceResponse: Decodable { let devices:[RemoteDevice];let results:[RemoteResult];let handoff:HandoffInfo?;let preferredDevice:String? }
private struct PreferredResponse:Decodable{let preferredDevice:String?}
private struct TasteResponse:Decodable{let artists:[String]}
private struct SharedTrack: Decodable, Identifiable { let provider:String;let id:String;let title:String;let artist:String;var key:String{provider+":"+id} }
private struct SharedPlaylist: Decodable, Identifiable { let id:String;let name:String;let tracks:[String] }
private struct SharedLibrary: Decodable { let revision:Int;let items:[SharedTrack];let playlists:[SharedPlaylist] }
private struct PairResponse: Decodable { let deviceId:String;let token:String }
private struct CommandResponse: Decodable { let id:String }
private struct EmptyResponse: Decodable { let ok:Bool }
private struct RelayError: LocalizedError { let message:String;let code:Int?;init(message:String,code:Int?=nil){self.message=message;self.code=code};var errorDescription:String?{message} }
private struct RelayErrorBody: Decodable { let error:String }
private final class NoRedirect: NSObject, URLSessionTaskDelegate {
 func urlSession(_ session:URLSession,task:URLSessionTask,willPerformHTTPRedirection response:HTTPURLResponse,newRequest request:URLRequest,completionHandler:@escaping(URLRequest?)->Void){completionHandler(nil)}
}
private enum ConnectVault {
 static let service="com.auralith.mobile.preview.connect"
 static let account="device-credential"
 static var query:[String:Any]{[kSecClass as String:kSecClassGenericPassword,kSecAttrService as String:service,kSecAttrAccount as String:account]}
 static func read()->ConnectConfig?{var q=query;q[kSecReturnData as String]=true;q[kSecMatchLimit as String]=kSecMatchLimitOne;var result:CFTypeRef?;guard SecItemCopyMatching(q as CFDictionary,&result)==errSecSuccess,let data=result as? Data else{return nil};return try? JSONDecoder().decode(ConnectConfig.self,from:data)}
 static func write(_ value:ConnectConfig)throws{let data=try JSONEncoder().encode(value);var q=query;q[kSecValueData as String]=data;q[kSecAttrAccessible as String]=kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly;let rc=SecItemAdd(q as CFDictionary,nil);if rc==errSecDuplicateItem{guard SecItemUpdate(query as CFDictionary,[kSecValueData as String:data] as CFDictionary)==errSecSuccess else{throw RelayError(message:"Salvataggio Keychain non riuscito")}}else if rc != errSecSuccess{throw RelayError(message:"Salvataggio Keychain non riuscito")}}
 static func clear(){SecItemDelete(query as CFDictionary)}
}
@MainActor private final class ConnectModel: ObservableObject {
 @Published var base=""
 @Published var name="iPhone"
 @Published var code=""
 @Published var invite=""
 func useInvite(){do{guard var u=URLComponents(string:invite.trimmingCharacters(in:.whitespacesAndNewlines)),let fragment=u.percentEncodedFragment,fragment.range(of:"^pair=[A-F0-9]{16}$",options:.regularExpression) != nil,u.query==nil else{throw RelayError(message:"Invito non valido")};u.fragment=nil;guard let raw=u.url?.absoluteString else{throw RelayError(message:"Invito non valido")};base=try endpoint(raw);code=String(fragment.dropFirst(5));invite="";status="Invito ricevuto: conferma Collega"}catch{status=error.localizedDescription}}
 @Published var config:ConnectConfig?=ConnectVault.read()
 @Published var devices:[RemoteDevice]=[]
 @Published var selected:String?
 @Published var preferredDevice:String?
 @Published var tasteArtists:[String]?
 func loadTaste()async{guard let c=config,!busy else{return};busy=true;defer{busy=false};do{let r:TasteResponse=try await api(c.base,"taste",token:c.token);guard config==c else{return};tasteArtists=r.artists}catch{status=error.localizedDescription}}
 func preferTarget()async{guard let c=config,let id=selected,!busy else{return};busy=true;defer{busy=false};do{let value:Any=preferredDevice==id ? NSNull() as Any:id as Any;let r:PreferredResponse=try await api(c.base,"device-priority",body:["id":value],token:c.token);guard config==c else{return};preferredDevice=r.preferredDevice}catch{status=error.localizedDescription}}
 @Published var status=""
 @Published var library:SharedLibrary?
 @Published var libraryNotice=""
 @Published var allowRemote=false
 @Published var transfer:HandoffInfo?
 private var handled:[String:String]=[:]
 @Published var busy=false
 private var pollBusy=false
 private var pending:String?
 private var pendingAt=Date.distantPast
 private let session:URLSession = {
  let c=URLSessionConfiguration.ephemeral;c.timeoutIntervalForRequest=6;c.timeoutIntervalForResource=8;c.requestCachePolicy = .reloadIgnoringLocalCacheData
  return URLSession(configuration:c,delegate:NoRedirect(),delegateQueue:nil)
 }()
 var target:RemoteDevice?{devices.first{$0.id==selected && $0.online && $0.state != nil}}
 func endpoint(_ input:String)throws->String{guard var c=URLComponents(string:input.trimmingCharacters(in:.whitespacesAndNewlines)),c.scheme?.lowercased()=="https",let host=c.host,!host.isEmpty,c.user==nil,c.password==nil,c.query==nil,c.fragment==nil,c.path.isEmpty||c.path=="/" else{throw RelayError(message:"Inserisci un indirizzo HTTPS valido")};c.path="";guard let url=c.url else{throw RelayError(message:"Indirizzo non valido")};return url.absoluteString}
 private func api<T:Decodable>(_ origin:String,_ route:String,body:[String:Any]?=nil,token:String?=nil)async throws->T{
  guard let url=URL(string:origin+"/api/"+route) else{throw RelayError(message:"Indirizzo non valido")};var req=URLRequest(url:url);req.httpMethod=body==nil ? "GET":"POST";req.setValue("application/json",forHTTPHeaderField:"Accept");if let token=token{req.setValue("Bearer "+token,forHTTPHeaderField:"Authorization")};if let body=body{req.setValue("application/json",forHTTPHeaderField:"Content-Type");req.httpBody=try JSONSerialization.data(withJSONObject:body)}
  let (data,response)=try await session.data(for:req);guard data.count<=524288,let http=response as? HTTPURLResponse else{throw RelayError(message:"Risposta non valida")};guard (200..<300).contains(http.statusCode)else{throw RelayError(message:(try? JSONDecoder().decode(RelayErrorBody.self,from:data).error) ?? "HTTP "+String(http.statusCode),code:http.statusCode)};return try JSONDecoder().decode(T.self,from:data)
 }
 func pair()async{guard !busy,config==nil else{return};busy=true;defer{busy=false};do{let origin=try endpoint(base);let r:PairResponse=try await api(origin,"pair",body:["name":name,"code":code]);let c=ConnectConfig(base:origin,deviceId:r.deviceId,token:r.token);try ConnectVault.write(c);config=c;code="";status="Associato";await poll()}catch{status=error.localizedDescription}}
 func publishAndReceive(_ local:LocalPlayer)async throws{guard let c=config else{return};var payload:[String:Any]=["unavailable":true];if allowRemote,!local.privateListening,let track=local.current{let key=await local.handoffKey();guard config==c,allowRemote,!local.privateListening,local.current?.id==track.id,!Task.isCancelled else{return};payload=["title":track.title,"artist":"","source":"Auralith iOS","playing":local.playing,"position":min(max(local.position,0),86400),"duration":min(max(local.duration,0),86400),"volume":local.remoteVolume];if let key=key{payload["mediaKey"]=key}};let _:EmptyResponse=try await api(c.base,"state",body:payload,token:c.token);let batch:IncomingBatch=try await api(c.base,"commands",token:c.token);guard config==c,!Task.isCancelled else{return};for cmd in batch.commands{let outcome:String;if let previous=handled[cmd.id]{outcome=previous}else{let guarded=cmd.expectedKey==nil || (cmd.expectedKey==local.cachedHandoffKey && !(cmd.action=="seek" && local.playing));outcome=allowRemote && !local.privateListening && guarded && local.current != nil && local.applyRemote(cmd.action,value:cmd.value) ? "forwarded":"rejected";if handled.count>=256{handled.removeAll()};handled[cmd.id]=outcome};let _:EmptyResponse=try await api(c.base,"ack",body:["id":cmd.id,"status":outcome],token:c.token)}}
 func stopSharing()async{allowRemote=false;guard let c=config else{return};do{let _:EmptyResponse=try await api(c.base,"state",body:["unavailable":true],token:c.token)}catch{}}
 func poll(local:LocalPlayer?=nil)async{guard let c=config,!pollBusy else{return};pollBusy=true;defer{pollBusy=false};do{if let local=local{try await publishAndReceive(local)};let r:DeviceResponse=try await api(c.base,"devices",token:c.token);guard config==c,!Task.isCancelled else{return};transfer=r.handoff;preferredDevice=r.preferredDevice;devices=r.devices.filter{$0.id != c.deviceId}.sorted{($0.id==preferredDevice ? 0:1)<($1.id==preferredDevice ? 0:1)};let available=devices.filter{$0.online && $0.state != nil};if !available.contains(where:{$0.id==selected}){selected=(available.first(where:{$0.id==preferredDevice}) ?? available.first)?.id};if let p=pending,let result=r.results.first(where:{$0.id==p}){status=result.status=="forwarded" ? "Comando inoltrato al player":"Comando rifiutato";pending=nil}else if pending != nil && Date().timeIntervalSince(pendingAt)>18{pending=nil;status="Conferma non ricevuta"}else if pending==nil{status="Connesso"}}catch{if !Task.isCancelled && config==c{status=error.localizedDescription}}}
 func command(_ action:String,value:Double?=nil)async{guard let c=config,let target=target,!busy else{return};busy=true;defer{busy=false};do{var body:[String:Any]=["target":target.id,"action":action];if let value=value{body["value"]=value};let r:CommandResponse=try await api(c.base,"command",body:body,token:c.token);guard config==c else{return};pending=r.id;pendingAt=Date();status="In attesa di conferma…"}catch{status=error.localizedDescription}}
 func prepareHandoff(_ local:LocalPlayer)async{guard let c=config,let target=target,let s=target.state,let expected=s.mediaKey,expected.hasPrefix("local-sha256:"),s.playing,allowRemote,!local.privateListening,!local.playing,!busy else{return};let original=local.current?.id;busy=true;status="Ricerca del file identico…";defer{busy=false};guard let found=await local.matchingLocalFile(expected),!Task.isCancelled else{status="File identico non trovato nei primi 50 file (512 MiB massimo). Importalo nel player.";return};do{let fresh:DeviceResponse=try await api(c.base,"devices",token:c.token);guard config==c,allowRemote,!local.privateListening,!Task.isCancelled,selected==target.id,local.current?.id==original,!local.playing,let r=fresh.devices.first(where:{$0.id==target.id&&$0.online})?.state,r.playing,r.mediaKey==expected,local.prepareHandoffFile(found,expected:expected) else{status="Preparazione annullata: stato cambiato";return};status="File identico preparato in pausa. Avvia il trasferimento dall’origine."}catch{status=error.localizedDescription}}
 func startHandoff()async{guard let c=config,let target=target,!busy else{return};busy=true;defer{busy=false};do{let result:HandoffInfo=try await api(c.base,"handoff",body:["target":target.id],token:c.token);guard config==c else{return};transfer=result}catch{status=error.localizedDescription}}
 func loadLibrary()async{guard let c=config,!busy else{return};busy=true;defer{busy=false};do{let result:SharedLibrary=try await api(c.base,"library",token:c.token);guard config==c else{return};library=result;libraryNotice="Libreria condivisa aggiornata"}catch{libraryNotice=error.localizedDescription}}
 func editLibrary(revision:Int,operation:[String:Any])async{guard let c=config,!busy,library?.revision==revision else{return};busy=true;defer{busy=false};var body=operation;body["revision"]=revision;do{let result:SharedLibrary=try await api(c.base,"library/edit",body:body,token:c.token);guard config==c else{return};library=result;libraryNotice="Modifica salvata nel cloud"}catch{guard config==c else{return};if let relay=error as? RelayError,relay.code==409{do{let fresh:SharedLibrary=try await api(c.base,"library",token:c.token);guard config==c else{return};library=fresh;libraryNotice="Modifica non applicata: libreria aggiornata. Controlla e riprova."}catch{libraryNotice=error.localizedDescription}}else{libraryNotice=error.localizedDescription}}}
 func revoke()async{guard let c=config,!busy else{return};busy=true;defer{busy=false};do{let _:EmptyResponse=try await api(c.base,"revoke",body:["id":c.deviceId],token:c.token);ConnectVault.clear();config=nil;devices=[];selected=nil;preferredDevice=nil;tasteArtists=nil;pending=nil;library=nil;libraryNotice="";allowRemote=false;handled.removeAll();status="Disconnesso"}catch{status=error.localizedDescription}}
}

private struct SharedPlaylistView: View {
 @ObservedObject var model:ConnectModel
 let playlist:SharedPlaylist
 let library:SharedLibrary
 @State private var renamed=""
 @State private var deleting=false
 @State private var adding=false
 private var title:String{"\(playlist.name) (\(playlist.tracks.count))"}
 private var available:[SharedTrack]{library.items.filter{!playlist.tracks.contains($0.key)}}
 private func send(_ action:String,_ values:[String:Any]=[:]){var op=values;op["action"]=action;op["id"]=playlist.id;let request=op;let revision=library.revision;Task{await model.editLibrary(revision:revision,operation:request)}}
 private func row(_ track:SharedTrack,_ index:Int)->some View {
  VStack(alignment:.leading,spacing:4){
   Text(track.title+" · "+track.artist).font(.subheadline)
   HStack{
    Button("↑"){send("move",["index":index,"track":track.key,"to":index-1])}.disabled(index==0)
    Button("↓"){send("move",["index":index,"track":track.key,"to":index+1])}.disabled(index==playlist.tracks.count-1)
    Button("Rimuovi",role:.destructive){send("remove",["index":index,"track":track.key])}
   }.buttonStyle(.bordered).font(.caption)
  }
 }
 var body:some View {
  DisclosureGroup(title){
   TextField("Nuovo nome",text:$renamed)
   Button("Rinomina"){send("rename",["name":renamed.trimmingCharacters(in:.whitespacesAndNewlines)])}.disabled(renamed.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty||renamed.count>100)
   Button("Aggiungi brano"){adding=true}.disabled(available.isEmpty)
   ForEach(Array(playlist.tracks.enumerated()),id:\.offset){entry in
    if let track=library.items.first(where:{$0.key==entry.element}){row(track,entry.offset)}
   }
   Button("Elimina playlist",role:.destructive){deleting=true}
  }
  .disabled(model.busy)
  .onAppear{renamed=playlist.name}
  .onChange(of:playlist.name){_,value in renamed=value}
  .confirmationDialog("Eliminare la playlist cloud? I brani restano nella libreria.",isPresented:$deleting){Button("Elimina",role:.destructive){send("delete")}}
  .sheet(isPresented:$adding){NavigationStack{List(available,id:\.key){track in Button(track.title+" · "+track.artist){adding=false;send("add",["track":track.key])}}.navigationTitle("Aggiungi brano").toolbar{ToolbarItem(placement:.cancellationAction){Button("Chiudi"){adding=false}}}}}
 }
}
private struct SharedLibraryView: View {
 @ObservedObject var model:ConnectModel
 @State private var newName=""
 @State private var query=""
 private func create(){guard let lib=model.library else{return};let name=newName.trimmingCharacters(in:.whitespacesAndNewlines);guard !name.isEmpty,name.count<=100 else{return};Task{await model.editLibrary(revision:lib.revision,operation:["action":"create","name":name]);if let current=model.library,current.revision != lib.revision,current.playlists.contains(where:{$0.name==name}){newName=""}}}
 var body:some View{
  VStack(alignment:.leading,spacing:10){
   Text("Libreria condivisa").font(.title2.bold())
   Text("Playlist cloud modificabili. Solo metadati; nessuna modifica diretta ai provider.").font(.caption).foregroundStyle(.secondary)
   Button("Aggiorna libreria"){Task{await model.loadLibrary()}}.buttonStyle(.bordered).disabled(model.busy)
   if !model.libraryNotice.isEmpty{Text(model.libraryNotice).font(.caption)}
   if let library=model.library{
    TextField("Nome nuova playlist",text:$newName).textFieldStyle(.roundedBorder)
    Button("Crea playlist",action:create).buttonStyle(.bordered).disabled(model.busy||newName.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty||newName.count>100)
    TextField("Cerca titolo o artista",text:$query).textFieldStyle(.roundedBorder)
    LibraryContents(model:model,library:library,query:query)
   }
  }.padding(16).background(.ultraThinMaterial,in:RoundedRectangle(cornerRadius:20))
 }
}
private struct LibraryContents: View {
 @ObservedObject var model:ConnectModel
 let library:SharedLibrary
 let query:String
 private var tracks:[SharedTrack]{let terms=query.lowercased().split(whereSeparator:{$0.isWhitespace});return library.items.filter{t in terms.allSatisfy{(t.title+" "+t.artist).lowercased().contains($0)}}}
 var body:some View {
  VStack(alignment:.leading,spacing:8){
   Text("\(library.items.count) brani · \(library.playlists.count) playlist").font(.caption).foregroundStyle(.secondary)
   ForEach(library.playlists){playlist in SharedPlaylistView(model:model,playlist:playlist,library:library)}
   ForEach(tracks,id:\.key){track in
    VStack(alignment:.leading){Text(track.title).font(.subheadline.weight(.medium));Text(track.artist).font(.caption).foregroundStyle(.secondary)}
   }
  }
 }
}
private struct ConnectPairView:View {
 @ObservedObject var model:ConnectModel
 var body:some View{
  VStack(alignment:.leading,spacing:12){
   Text("Associa questo iPhone").font(.title2.bold())
   Text("Genera un codice dal PC. Scade dopo due minuti.").font(.footnote).foregroundStyle(.secondary)
   TextField("Indirizzo HTTPS del relay",text:$model.base).keyboardType(.URL).textInputAutocapitalization(.never).autocorrectionDisabled().textFieldStyle(.roundedBorder)
   TextField("Nome dispositivo",text:$model.name).textFieldStyle(.roundedBorder)
   TextField("Codice associazione",text:$model.code).textInputAutocapitalization(.characters).autocorrectionDisabled().textFieldStyle(.roundedBorder)
   TextField("Incolla link di invito HTTPS",text:$model.invite).keyboardType(.URL).textInputAutocapitalization(.never).autocorrectionDisabled().textFieldStyle(.roundedBorder)
   Button("Usa link di invito"){model.useInvite()}.buttonStyle(.bordered)
   Button{Task{await model.pair()}}label:{Text("Collega").frame(maxWidth:.infinity)}.buttonStyle(.borderedProminent).disabled(model.busy)
  }.padding(18).background(.ultraThinMaterial,in:RoundedRectangle(cornerRadius:24))
 }
}
private struct ConnectDeviceRow:View{
 let device:RemoteDevice
 let selected:Bool
 let preferred:Bool
 let choose:()->Void
 var body:some View{
  Button(action:choose){
   HStack{
    Image(systemName:"speaker.wave.2")
    VStack(alignment:.leading){Text(device.name+(preferred ? " · Preferito":"")).fontWeight(.medium);Text(device.online ? "Online":"Offline").font(.caption).foregroundStyle(.secondary)}
    Spacer()
    if selected{Image(systemName:"checkmark.circle.fill").foregroundStyle(.mint)}
   }.padding(14).frame(maxWidth:.infinity,alignment:.leading).background(.thinMaterial,in:RoundedRectangle(cornerRadius:15))
  }.buttonStyle(.plain).disabled(!device.online || device.state==nil)
 }
}
private struct ConnectRemoteCard:View{
 @ObservedObject var local:LocalPlayer
 @ObservedObject var model:ConnectModel
 let target:RemoteDevice
 let state:RemoteState
 let transfer:()->Void
 let prepare:()->Void
 @State private var seeking=false
 @State private var seek=0.0
 @State private var adjusting=false
 @State private var volume=0.0
 private func format(_ seconds:Double)->String{let s=Int(max(0,min(seconds,86400)));return String(format:"%d:%02d",s/60,s%60)}
 private var canTransfer:Bool{model.allowRemote && local.playing && local.cachedHandoffKey != nil && local.cachedHandoffKey == state.mediaKey && !state.playing}
 private var progress:Binding<Double>{Binding(get:{seeking ? seek:min(state.position,max(state.duration,1))},set:{seek=$0})}
 private func seekChanged(_ editing:Bool){if editing{seek=state.position;seeking=true}else{seeking=false;Task{await model.command("seek",value:seek)}}}
 private func volumeBinding(_ current:Double)->Binding<Double>{Binding(get:{adjusting ? volume:current},set:{volume=$0})}
 private func volumeChanged(_ editing:Bool,_ current:Double){if editing{volume=current;adjusting=true}else{adjusting=false;Task{await model.command("volume",value:volume)}}}
 private var controls:some View{
  HStack(spacing:26){
   Spacer()
   Button{Task{await model.command("previous")}}label:{Image(systemName:"backward.fill").font(.title)}
   Button{Task{await model.command(state.playing ? "pause":"play")}}label:{Image(systemName:state.playing ? "pause.circle.fill":"play.circle.fill").font(.system(size:56))}
   Button{Task{await model.command("next")}}label:{Image(systemName:"forward.fill").font(.title)}
   Spacer()
  }.buttonStyle(.plain).disabled(model.busy)
 }
 var body:some View{
  VStack(alignment:.leading,spacing:16){
   Text(target.name).font(.caption).foregroundStyle(.mint)
   Text(state.title).font(.title2.bold())
   Text(state.artist).foregroundStyle(.secondary)
   Slider(value:progress,in:0...max(state.duration,1),onEditingChanged:seekChanged)
   HStack{Text(format(state.position));Spacer();Text(format(state.duration))}.font(.caption)
   controls
   if canTransfer{Button("Trasferisci al dispositivo selezionato",action:transfer).buttonStyle(.borderedProminent).disabled(model.busy)}
   if model.allowRemote && !local.playing && state.playing && state.mediaKey?.hasPrefix("local-sha256:")==true && local.cachedHandoffKey != state.mediaKey{Button("Prepara lo stesso file su iPhone",action:prepare).buttonStyle(.bordered).disabled(model.busy)}
   if let current=state.volume{
    Label("Volume",systemImage:"speaker.wave.2")
    Slider(value:volumeBinding(current),in:0...1,onEditingChanged:{editing in volumeChanged(editing,current)})
   }
  }.padding(20).background(.ultraThinMaterial,in:RoundedRectangle(cornerRadius:26))
 }
}
struct ConnectView: View {
 @ObservedObject var local:LocalPlayer
 @Environment(\.dismiss) private var dismiss
 @Environment(\.scenePhase) private var phase
 @StateObject private var model=ConnectModel()
 @State private var confirming=false
 @State private var confirmingHandoff=false
 @State private var confirmingPrepare=false
 private var transferLabel:String?{
  guard let t=model.transfer else{return nil}
  if t.status=="complete"{return "Trasferimento confermato"}
  if t.status=="failed"{return "Trasferimento non completato: "+t.reason}
  return "Trasferimento in corso…"
 }
 @ViewBuilder private var connected:some View{
  Toggle("Consenti controllo del player iOS (schermata aperta)",isOn:$model.allowRemote).disabled(local.privateListening)
  if local.privateListening{Text("Condivisione player disattivata in ascolto privato.").font(.caption)}
  Text("Dispositivi").font(.title2.bold())
  ForEach(model.devices){device in ConnectDeviceRow(device:device,selected:model.selected==device.id,preferred:model.preferredDevice==device.id,choose:{model.selected=device.id})}
  if let target=model.target,let state=target.state{ConnectRemoteCard(local:local,model:model,target:target,state:state,transfer:{confirmingHandoff=true},prepare:{confirmingPrepare=true})}
  else{Text("Nessun player remoto disponibile.").foregroundStyle(.secondary)}
  Button(model.selected != nil && model.selected==model.preferredDevice ? "Rimuovi priorità":"Preferisci dispositivo"){Task{await model.preferTarget()}}.buttonStyle(.bordered).disabled(model.selected==nil || model.busy)
  SharedLibraryView(model:model)
  VStack(alignment:.leading,spacing:10){Text("Cloud Taste DNA").font(.title2.bold());Text("Artisti condivisi volontariamente, senza cronologia.").font(.caption);Button("Carica profilo condiviso"){Task{await model.loadTaste()}}.buttonStyle(.bordered).disabled(model.busy);if let artists=model.tasteArtists{Text(artists.isEmpty ? "Nessun artista condiviso":artists.joined(separator:" · "))}}.padding(16).background(.ultraThinMaterial,in:RoundedRectangle(cornerRadius:20))
  Button("Revoca associazione",role:.destructive){confirming=true}.disabled(model.busy)
 }
 private var content:some View{
  VStack(alignment:.leading,spacing:18){
   Text("Auralith Connect").font(.largeTitle.bold())
   Text("Controllo remoto · Anteprima nativa").foregroundStyle(.secondary)
   if model.config==nil{ConnectPairView(model:model)}else{connected}
   if let label=transferLabel{Text(label).font(.footnote).foregroundStyle(.mint)}
   Text(model.status).font(.footnote).foregroundStyle(.secondary)
   Text("L’audio resta sul dispositivo remoto. Il player locale funziona indipendentemente.").font(.caption).foregroundStyle(.secondary)
  }.padding(22)
 }
 var body:some View{
  NavigationStack{
   ScrollView{content}
    .background(LinearGradient(colors:[Color(red:0.14,green:0.12,blue:0.24),.black],startPoint:.topLeading,endPoint:.bottomTrailing).ignoresSafeArea())
    .toolbar{ToolbarItem(placement:.cancellationAction){Button("Chiudi"){dismiss()}}}
    .confirmationDialog("Revocare questo dispositivo?",isPresented:$confirming){Button("Revoca",role:.destructive){Task{await model.revoke()}}}
    .confirmationDialog("Cercare il file identico nei primi 50 file locali, fino a 512 MiB? Nessun audio verrà inviato.",isPresented:$confirmingPrepare){Button("Cerca file"){Task{await model.prepareHandoff(local)}}}
    .alert("Trasferire la riproduzione?",isPresented:$confirmingHandoff){Button("Trasferisci"){Task{await model.startHandoff()}};Button("Annulla",role:.cancel){}}
  }.preferredColorScheme(.dark)
  .onDisappear{Task{await model.stopSharing()}}
  .task(id:phase){guard phase == .active else{await model.stopSharing();return};while !Task.isCancelled{await model.poll(local:local);do{try await Task.sleep(nanoseconds:2_500_000_000)}catch{return}}}
 }
}
