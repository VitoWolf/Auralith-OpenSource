import SwiftUI
import WidgetKit
private struct AuralithHomeEntry:TimelineEntry{let date:Date;let snapshot:SignatureHomeSnapshot?}
private struct AuralithHomeProvider:TimelineProvider{
 func placeholder(in context:Context)->AuralithHomeEntry{.init(date:Date(),snapshot:nil)}
 func getSnapshot(in context:Context,completion:@escaping(AuralithHomeEntry)->Void){completion(.init(date:Date(),snapshot:SignatureHomeSnapshot.read()))}
 func getTimeline(in context:Context,completion:@escaping(Timeline<AuralithHomeEntry>)->Void){let now=Date();if let item=SignatureHomeSnapshot.read(now:now){let expires=item.updated.addingTimeInterval(900);completion(Timeline(entries:[.init(date:now,snapshot:item),.init(date:expires,snapshot:nil)],policy:.after(expires)))}else{completion(Timeline(entries:[.init(date:now,snapshot:nil)],policy:.after(now.addingTimeInterval(900))))}}
}
struct AuralithHomeWidget:Widget{
 let kind=SignatureHomeSnapshot.kind
 var body:some WidgetConfiguration{StaticConfiguration(kind:kind,provider:AuralithHomeProvider()){entry in
  VStack(alignment:.leading,spacing:9){HStack{Image(systemName:"waveform").foregroundStyle(.mint);Text("Auralith").font(.caption.bold());Spacer()};Spacer();Text(entry.snapshot?.title ?? "Apri Auralith").font(.headline).lineLimit(2);if let item=entry.snapshot{Label(item.playing ? "Ultimo stato: play":"Ultimo stato: pausa",systemImage:item.playing ? "play.fill":"pause.fill").font(.caption2);Text(item.updated,style:.time).font(.caption2).foregroundStyle(.secondary)}else{Text("Player musicale").font(.caption).foregroundStyle(.secondary)}}.frame(maxWidth:.infinity,maxHeight:.infinity,alignment:.leading).containerBackground(for:.widget){Color(red:0.12,green:0.12,blue:0.20)}
 }.configurationDisplayName("Auralith · Now Playing").description("Mostra l’ultimo stato condiviso e apre il player.").supportedFamilies([.systemSmall,.systemMedium])}
}
