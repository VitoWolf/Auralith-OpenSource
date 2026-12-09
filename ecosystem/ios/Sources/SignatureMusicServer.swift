import Foundation
import SwiftUI
import CryptoKit

struct SignatureMusicServer {
 enum Quality:String,CaseIterable,Identifiable {
  case original,high,standard,saver
  var id:String{rawValue}
  var label:String{switch self{case .original:return "Originale";case .high:return "Alta · max 320 kbps";case .standard:return "Standard · max 160 kbps";case .saver:return "Risparmio dati · max 96 kbps"}}
  var parameters:[URLQueryItem]{switch self{case .original:return [.init(name:"format",value:"raw")];case .high:return [.init(name:"maxBitRate",value:"320")];case .standard:return [.init(name:"maxBitRate",value:"160")];case .saver:return [.init(name:"maxBitRate",value:"96")]}}
 }
 private let base:URLComponents
 private let username:String
 private let password:String
 private static func fail(_ message:String)->NSError{NSError(domain:"AuralithMusicServer",code:1,userInfo:[NSLocalizedDescriptionKey:message])}
 init(address:String,username:String,password:String)throws{
  guard address.utf8.count<=2048,let parts=URLComponents(string:address.trimmingCharacters(in:.whitespacesAndNewlines)),parts.scheme?.lowercased()=="https",let host=parts.host,!host.isEmpty,parts.user==nil,parts.password==nil,parts.query==nil,parts.fragment==nil,parts.url != nil,!username.isEmpty,username.count<=200,!password.isEmpty,password.count<=512 else{throw Self.fail("Server HTTPS o credenziali non validi")}
  base=parts;self.username=username;self.password=password
 }
 private func endpoint(_ method:String,_ extra:[URLQueryItem]=[])throws->URL{
  guard ["ping","search3","stream","download"].contains(method) else{throw Self.fail("Metodo non valido")}
  let salt=UUID().uuidString.replacingOccurrences(of:"-",with:"").lowercased()
  let token=Insecure.MD5.hash(data:Data((password+salt).utf8)).map{String(format:"%02x",$0)}.joined()
  var parts=base
  let prefix=parts.percentEncodedPath.replacingOccurrences(of:"/+$",with:"",options:.regularExpression)
  parts.percentEncodedPath=prefix+"/rest/"+method+".view"
  parts.queryItems=[.init(name:"u",value:username),.init(name:"t",value:token),.init(name:"s",value:salt),.init(name:"v",value:"1.16.1"),.init(name:"c",value:"Auralith"),.init(name:"f",value:"json")]+extra
  guard let url=parts.url else{throw Self.fail("URL non valido")}
  return url
 }
 private func request(_ method:String,_ extra:[URLQueryItem]=[])async throws->[String:Any]{
  let config=URLSessionConfiguration.ephemeral
  config.timeoutIntervalForRequest=15;config.timeoutIntervalForResource=30;config.urlCache=nil;config.httpCookieStorage=nil;config.httpShouldSetCookies=false
  let session=URLSession(configuration:config,delegate:SignatureNoRedirect(),delegateQueue:nil)
  defer{session.invalidateAndCancel()}
  let (bytes,response)=try await session.bytes(for:URLRequest(url:try endpoint(method,extra)))
  guard let http=response as? HTTPURLResponse,(200...299).contains(http.statusCode),response.expectedContentLength<=2097152 else{throw Self.fail("Server non disponibile")}
  var data=Data()
  for try await byte in bytes{try Task.checkCancellation();guard data.count<2097152 else{throw Self.fail("Risposta troppo grande")};data.append(byte)}
  guard let root=try JSONSerialization.jsonObject(with:data) as? [String:Any],let body=root["subsonic-response"] as? [String:Any],body["status"] as? String=="ok" else{throw Self.fail("Richiesta rifiutata dal server")}
  return body
 }
 func ping()async throws{_ = try await request("ping")}
 func search(_ query:String,quality:Quality)async throws->[AuthorizedCatalogTrack]{
  let clean=query.trimmingCharacters(in:.whitespacesAndNewlines)
  guard !clean.isEmpty,clean.count<=200 else{throw Self.fail("Ricerca non valida")}
  let result=try await request("search3",[.init(name:"query",value:clean),.init(name:"artistCount",value:"0"),.init(name:"albumCount",value:"0"),.init(name:"songCount",value:"60")])
  let songs=(result["searchResult3"] as? [String:Any])?["song"] as? [[String:Any]] ?? []
  var seen=Set<String>()
  func label(_ value:Any?,fallback:String="")->String{let s=String((value as? String ?? "").prefix(200)).trimmingCharacters(in:.whitespacesAndNewlines);return s.isEmpty ? fallback:s}
  return try songs.prefix(60).compactMap{song in
   guard let id=song["id"] as? String,!id.isEmpty,id.count<=512,seen.insert(id).inserted,song["isVideo"] as? Bool != true else{return nil}
   let param=URLQueryItem(name:"id",value:id)
   return AuthorizedCatalogTrack(id:id,title:label(song["title"],fallback:"Brano"),artist:label(song["artist"]),album:label(song["album"]),url:try endpoint("stream",[param]+quality.parameters),originalURL:try endpoint("download",[param]))
  }
 }
}

struct SignatureMusicServerView:View {
 @ObservedObject var model:LocalPlayer
 @Environment(\.dismiss) private var dismiss
 @State private var address=""
 @State private var username=""
 @State private var password=""
 @State private var query=""
 @State private var quality=SignatureMusicServer.Quality.original
 @State private var status="Collega il tuo server Subsonic o Navidrome"
 @State private var client:SignatureMusicServer?
 @State private var tracks:[AuthorizedCatalogTrack]=[]
 @State private var busy=false
 @State private var task:Task<Void,Never>?
 @State private var generation=UUID()
 @State private var pendingDownload:AuthorizedCatalogTrack?
 @State private var confirmDownload=false
 private func reset(){
  generation=UUID();task?.cancel();task=nil;client=nil;tracks=[];busy=false;password="";status="Server scollegato"
 }
 private func connect(){
  guard !busy,!model.privateListening else{return}
  do{
   let candidate=try SignatureMusicServer(address:address,username:username,password:password)
   password="";busy=true;status="Connessione…";let token=UUID();generation=token
   task=Task{@MainActor in
    do{try await candidate.ping();guard !Task.isCancelled,generation==token else{return};client=candidate;status="Server collegato"}
    catch{guard generation==token else{return};status="Connessione non riuscita: controlla HTTPS e credenziali"}
    if generation==token{busy=false;task=nil}
   }
  }catch{password="";status="Indirizzo HTTPS o credenziali non validi"}
 }
 private func search(){
  guard let client=client,!busy,!model.privateListening else{return}
  let requested=query;let profile=quality;let token=UUID();generation=token;busy=true;tracks=[];status="Ricerca…"
  task=Task{@MainActor in
   do{let result=try await client.search(requested,quality:profile);guard !Task.isCancelled,generation==token else{return};tracks=result;status=result.isEmpty ? "Nessun brano":"\(result.count) risultati"}
   catch{guard generation==token else{return};status="Ricerca non riuscita"}
   if generation==token{busy=false;task=nil}
  }
 }
 var body:some View{
  NavigationStack{
   List{
    if client==nil{
     Section("Server musicale personale"){
      TextField("https://server.example",text:$address).textInputAutocapitalization(.never).keyboardType(.URL).autocorrectionDisabled()
      TextField("Nome utente",text:$username).textInputAutocapitalization(.never).autocorrectionDisabled()
      SecureField("Password",text:$password)
      Button("Collega server"){connect()}.disabled(busy || model.privateListening)
     }
    }else{
     Section("Music Hub"){
      Picker("Qualità",selection:$quality){ForEach(SignatureMusicServer.Quality.allCases){q in Text(q.label).tag(q)}}
      TextField("Cerca titolo o artista",text:$query).submitLabel(.search).onSubmit{search()}
      Button("Cerca online"){search()}.disabled(busy || query.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty)
      Button("Scollega",role:.destructive){reset()}
      if !tracks.isEmpty{Button("Riproduci tutti"){model.playCatalog(tracks,index:0);dismiss()}}
     }
     Section("Risultati"){
      ForEach(Array(tracks.enumerated()),id:\.element.id){i,track in
       HStack{
        Button{model.playCatalog(tracks,index:i);dismiss()}label:{VStack(alignment:.leading){Text(track.title);Text(track.artist+" · "+track.album).font(.caption).foregroundStyle(.secondary)}}.buttonStyle(.borderless)
        Spacer()
        Button{pendingDownload=track;confirmDownload=true}label:{Image(systemName:"arrow.down.circle").font(.title2)}
         .buttonStyle(.borderless).accessibilityLabel("Scarica originale").disabled(model.offlineProgress != nil || model.privateListening)
       }
      }
     }
    }
    Section{if busy{ProgressView()};Text(status).font(.caption);Text("Credenziali temporanee. Il server deve essere raggiungibile in HTTPS. Nessun URL o password viene sincronizzato.").font(.caption).foregroundStyle(.secondary)}
   }
   .navigationTitle("Music Hub")
   .toolbar{ToolbarItem(placement:.cancellationAction){Button("Chiudi"){dismiss()}}}
   .alert("Salva originale offline",isPresented:$confirmDownload){
    Button("Scarica"){if let track=pendingDownload{model.downloadCatalog(track)};pendingDownload=nil;dismiss()}
    Button("Annulla",role:.cancel){pendingDownload=nil}
   }message:{Text("Scarica il file originale soltanto se sei autorizzato a conservarne una copia.")}
   .onChange(of:quality){_,_ in if client != nil{generation=UUID();task?.cancel();task=nil;busy=false;tracks=[];status="Qualità cambiata · cerca nuovamente"}}
   .onChange(of:model.privateListening){_,enabled in if enabled{reset()}}
   .onDisappear{reset()}
  }
 }
}
