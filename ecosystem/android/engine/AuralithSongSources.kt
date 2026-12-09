package com.opentune.playback
import android.content.Context
import androidx.media3.datasource.DataSource

/** Public entry point for the existing upstream routing factory, with no resolver changes. */
@androidx.annotation.OptIn(androidx.media3.common.util.UnstableApi::class)
object AuralithSongSources {
 fun factory(context:Context):DataSource.Factory=SongSources(context).routing
}
