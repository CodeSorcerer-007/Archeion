package org.archeion.companion.ui.theme

import android.app.Activity
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Typography
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.SideEffect
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.platform.LocalView

private val DarkColorScheme = darkColorScheme(
    primary = ArcheionDarkPrimary,
    onPrimary = ArcheionDarkOnPrimary,
    primaryContainer = ArcheionDarkPrimaryContainer,
    onPrimaryContainer = ArcheionDarkOnPrimaryContainer,
    secondary = ArcheionDarkSecondary,
    onSecondary = ArcheionDarkOnSecondary,
    secondaryContainer = ArcheionDarkSecondaryContainer,
    onSecondaryContainer = ArcheionDarkOnSecondaryContainer,
    tertiary = ArcheionBrass,
    tertiaryContainer = ArcheionDarkTertiaryContainer,
    onTertiaryContainer = ArcheionDarkOnTertiaryContainer,
    background = ArcheionDarkBackground,
    onBackground = ArcheionDarkOnSurface,
    surface = ArcheionDarkSurface,
    onSurface = ArcheionDarkOnSurface,
    surfaceVariant = ArcheionDarkSurfaceVariant,
    onSurfaceVariant = ArcheionDarkOnSurfaceVariant
)

private val LightColorScheme = lightColorScheme(
    primary = ArcheionPrimary,
    onPrimary = ArcheionOnPrimary,
    primaryContainer = ArcheionPrimaryContainer,
    onPrimaryContainer = ArcheionOnPrimaryContainer,
    secondary = ArcheionSecondary,
    onSecondary = ArcheionOnSecondary,
    secondaryContainer = ArcheionSecondaryContainer,
    onSecondaryContainer = ArcheionOnSecondaryContainer,
    tertiary = ArcheionBrass,
    tertiaryContainer = ArcheionTertiaryContainer,
    onTertiaryContainer = ArcheionOnTertiaryContainer,
    background = ArcheionBackground,
    onBackground = ArcheionOnBackground,
    surface = ArcheionSurface,
    onSurface = ArcheionOnSurface,
    surfaceVariant = ArcheionSurfaceVariant,
    onSurfaceVariant = ArcheionOnSurfaceVariant
)

@Composable
fun ArcheionCompanionTheme(
    darkTheme: Boolean = isSystemInDarkTheme(),
    content: @Composable () -> Unit
) {
    val colorScheme = if (darkTheme) DarkColorScheme else LightColorScheme
    val view = LocalView.current
    if (!view.isInEditMode) {
        SideEffect {
            val window = (view.context as? Activity)?.window
            if (window != null) {
                window.statusBarColor = ArcheionDeepInk.toArgb()
            }
        }
    }

    MaterialTheme(
        colorScheme = colorScheme,
        typography = Typography(),
        content = content
    )
}
