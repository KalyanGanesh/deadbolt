package app.deadbolt.android.ui.theme

import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Typography
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.sp

/**
 * DeadBolt Frost Glass Dark Palette (matches locked Windows default theme).
 * Strictly NO red glow anywhere — calm amber/rose text tokens paired with icons.
 */
object DeadBoltColors {
    val Background = Color(0xFF0B1220)
    val Surface = Color(0xFF11192A)
    val SurfaceElevated = Color(0xFF18243A)
    val SurfaceMuted = Color(0xFF1E2C44)
    val Border = Color(0xFF334155)
    val Primary = Color(0xFF38BDF8)
    val OnPrimary = Color(0xFF041E2F)
    val Secondary = Color(0xFF818CF8)
    val Foreground = Color(0xFFF1F5F9)
    val Muted = Color(0xFF9EB0C8)
    val Ok = Color(0xFF34D399)
    val Warn = Color(0xFFFBBF24)
    val AlertText = Color(0xFFFDA4AF)
}

private val DarkScheme = darkColorScheme(
    primary = DeadBoltColors.Primary,
    onPrimary = DeadBoltColors.OnPrimary,
    secondary = DeadBoltColors.Secondary,
    background = DeadBoltColors.Background,
    onBackground = DeadBoltColors.Foreground,
    surface = DeadBoltColors.Surface,
    onSurface = DeadBoltColors.Foreground,
    surfaceVariant = DeadBoltColors.SurfaceMuted,
    onSurfaceVariant = DeadBoltColors.Muted,
    outline = DeadBoltColors.Border,
)

private val AppTypography = Typography(
    headlineSmall = TextStyle(fontSize = 22.sp, fontWeight = FontWeight.Bold, letterSpacing = (-0.3).sp),
    titleMedium = TextStyle(fontSize = 16.sp, fontWeight = FontWeight.SemiBold),
    titleSmall = TextStyle(fontSize = 14.sp, fontWeight = FontWeight.SemiBold),
    bodyMedium = TextStyle(fontSize = 13.sp, lineHeight = 18.sp),
    bodySmall = TextStyle(fontSize = 12.sp, lineHeight = 16.sp),
    labelSmall = TextStyle(fontSize = 11.sp, fontWeight = FontWeight.Medium),
)

@Composable
fun DeadBoltTheme(content: @Composable () -> Unit) {
    MaterialTheme(
        colorScheme = DarkScheme,
        typography = AppTypography,
        content = content,
    )
}
