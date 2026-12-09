import Foundation
import SwiftUI
struct AuthorizedCatalogTrack:Identifiable,Decodable{
 let id:String
 let title:String
 let artist:String
 let album:String
 let url:URL
 let originalURL:URL?
 init(id:String,title:String,artist:String,album:String,url:URL,originalURL:URL?=nil){self.id=id;self.title=title;self.artist=artist;self.album=album;self.url=url;self.originalURL=originalURL}
}
enum AuthorizedCatalog{
 private struct Manifest:Decodable{let format:String;let tracks:[RawTrack]}
 private struct RawTrack:Decodable{let id:String;let title:String;let artist:String;let album:String?;let url:String}
 private static func fail(_ message:String)->NSError{NSError(domain:"AuralithCatalog",code:1,userInfo:[NSLocalizedDescriptionKey:message])}
 static func parse(_ data:Data)throws->[AuthorizedCatalogTrack]{
  guard data.count<=1048576 else{throw fail("Catalogo troppo grande")}
  let root=try JSONDecoder().decode(Manifest.self,from:data)
  guard root.format=="auralith-authorized-catalog-v1",(1...500).contains(root.tracks.count) else{throw fail("Formato catalogo non valido")}
  var ids=Set<String>()
  func text(_ value:String,_ max:Int,_ required:Bool=true)throws->String{let t=value.trimmingCharacters(in:.whitespacesAndNewlines);guard t.utf16.count<=max,!t.unicodeScalars.contains(where:{CharacterSet.controlCharacters.contains($0)}),!required || !t.isEmpty else{throw fail("Metadati non validi")};return t}
  return try root.tracks.map{r in
   let id=try text(r.id,80);guard id.range(of:"^[A-Za-z0-9._-]{1,80}$",options:.regularExpression) != nil,ids.insert(id).inserted else{throw fail("ID non valido o duplicato")}
   let raw=try text(r.url,4096);guard let u=URLComponents(string:raw),u.scheme?.lowercased()=="https",let host=u.host,!host.isEmpty,u.user==nil,u.password==nil,u.fragment==nil,let url=u.url else{throw fail("URL HTTPS non valido")}
   return AuthorizedCatalogTrack(id:id,title:try text(r.title,200),artist:try text(r.artist,200),album:try text(r.album ?? "",200,false),url:url)
  }
 }
 static func search(_ items:[AuthorizedCatalogTrack],_ query:String)->[AuthorizedCatalogTrack]{let terms=query.lowercased().split(whereSeparator:{ $0.isWhitespace });return items.filter{t in let label=(t.title+" "+t.artist+" "+t.album).lowercased();return terms.allSatisfy{label.contains($0)}}}
}
struct AuthorizedCatalogView: View {
    @ObservedObject var model: LocalPlayer
    @Environment(\.dismiss) private var dismiss
    @State private var query = ""
    @State private var pendingDownload:AuthorizedCatalogTrack?
    @State private var confirmDownload=false

    private var matches: [AuthorizedCatalogTrack] {
        AuthorizedCatalog.search(model.catalog, query)
    }

    var body: some View {
        NavigationStack {
            List {
                Section {
                    Text("Catalogo temporaneo di sorgenti audio autorizzate. Nessun URL viene sincronizzato. Salva offline soltanto i file che hai diritto di conservare.")
                        .font(.caption)
                    if !matches.isEmpty {
                        Button("Riproduci tutti i risultati") {
                            model.playCatalog(matches, index: 0)
                            dismiss()
                        }
                    }
                }
                Section("Brani") {
                    if matches.isEmpty {
                        Text("Nessun risultato. Importa un catalogo JSON dalla Home.")
                    }
                    ForEach(Array(matches.enumerated()), id: \.element.id) { index, track in
                        HStack{
                            Button {
                                model.playCatalog(matches, index: index)
                                dismiss()
                            } label: {
                                VStack(alignment: .leading) {
                                    Text(track.title)
                                    Text(track.artist + " · " + track.album)
                                        .font(.caption)
                                        .foregroundStyle(.secondary)
                                }
                            }.buttonStyle(.borderless)
                            Spacer()
                            Button{
                                pendingDownload=track
                                confirmDownload=true
                            }label:{Image(systemName:"arrow.down.circle").font(.title2)}
                            .buttonStyle(.borderless)
                            .accessibilityLabel("Salva offline")
                            .disabled(model.privateListening || model.offlineProgress != nil)
                        }
                    }
                }
            }
            .alert("Salva originale offline",isPresented:$confirmDownload){
                Button("Scarica"){if let track=pendingDownload{model.downloadCatalog(track)};pendingDownload=nil;dismiss()}
                Button("Annulla",role:.cancel){pendingDownload=nil}
            }message:{Text("Conferma solo se sei autorizzato a conservare una copia del file audio originale. Il download resta nel dispositivo.")}
            .searchable(text: $query, prompt: "Brani, artisti, album")
            .navigationTitle("Catalogo musicale")
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Chiudi") { dismiss() }
                }
            }
        }
    }
}
