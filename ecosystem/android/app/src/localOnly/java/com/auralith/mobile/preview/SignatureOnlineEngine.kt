package com.auralith.mobile.preview
import android.content.Context
import androidx.media3.common.MediaItem
import androidx.media3.exoplayer.source.DefaultMediaSourceFactory
import androidx.media3.exoplayer.source.MediaSource

@androidx.annotation.OptIn(androidx.media3.common.util.UnstableApi::class)
internal object SignatureOnlineEngine {
 val available=false
 fun initialize(context:Context){error("OpenTune non incluso in questa build")}
 fun search(query:String):List<MediaItem> = error("OpenTune non incluso in questa build")
 fun factory(context:Context):MediaSource.Factory=DefaultMediaSourceFactory(context)
}
