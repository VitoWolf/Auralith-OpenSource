import ActivityKit
import SwiftUI
import WidgetKit
struct AuralithLiveWidget:Widget {
 var body:some WidgetConfiguration {
  ActivityConfiguration(for:SignatureLiveAttributes.self){context in
   VStack(alignment:.leading,spacing:9){
    HStack{Image(systemName:"waveform").foregroundStyle(.mint);Text("Auralith").font(.caption.bold());Spacer();Text(context.isStale ? "Non aggiornato":context.state.playing ? "In riproduzione":"In pausa").font(.caption)}
    Text(context.state.title).font(.headline).lineLimit(1)
    if context.state.duration>0{ProgressView(value:min(context.state.position,context.state.duration),total:context.state.duration).tint(.mint)}
   }.padding().activityBackgroundTint(Color(red:0.12,green:0.12,blue:0.19)).activitySystemActionForegroundColor(.white)
  } dynamicIsland:{context in
   DynamicIsland{
    DynamicIslandExpandedRegion(.leading){Image(systemName:"waveform").foregroundStyle(.mint)}
    DynamicIslandExpandedRegion(.trailing){Image(systemName:context.state.playing ? "play.fill":"pause.fill")}
    DynamicIslandExpandedRegion(.bottom){VStack{Text(context.state.title).font(.headline).lineLimit(1);if context.state.duration>0{ProgressView(value:min(context.state.position,context.state.duration),total:context.state.duration).tint(.mint)}}}
   }compactLeading:{Image(systemName:"waveform").foregroundStyle(.mint)}compactTrailing:{Image(systemName:context.state.playing ? "play.fill":"pause.fill")}minimal:{Image(systemName:"waveform").foregroundStyle(.mint)}
  }
 }
}

@main struct AuralithWidgetBundle:WidgetBundle{var body:some Widget{AuralithLiveWidget();AuralithHomeWidget()}}
