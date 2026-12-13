package app.screenkey.android

import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.DashPathEffect
import android.graphics.Paint
import android.graphics.Path
import android.util.AttributeSet
import android.view.View
import kotlin.math.roundToInt

/** Same graph as the PC app: full transition on X, smooth bed/wake curves, goal and current bed lines, vertical now. */
class ScheduleGraphView @JvmOverloads constructor(
    context: Context,
    attrs: AttributeSet? = null
) : View(context, attrs) {

    data class Point(val day: Int, val bed: Int, val wake: Int)

    var totalDays: Int = 28
    var goalBed: Int = 22 * 60
    var currentBed: Int = 22 * 60
    var nowDay: Int = 0
    var points: List<Point> = demo()

    private val bedPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.parseColor("#1F3A5F"); strokeWidth = 5f; style = Paint.Style.STROKE }
    private val wakePaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.parseColor("#C27A3A"); strokeWidth = 5f; style = Paint.Style.STROKE }
    private val goalPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.parseColor("#2F6B4F"); strokeWidth = 3f; style = Paint.Style.STROKE
        pathEffect = DashPathEffect(floatArrayOf(12f, 8f), 0f)
    }
    private val currentPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.parseColor("#8A6D3B"); strokeWidth = 3f; style = Paint.Style.STROKE
        pathEffect = DashPathEffect(floatArrayOf(8f, 8f), 0f)
    }
    private val nowPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.parseColor("#C43C3C"); strokeWidth = 4f }
    private val label = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.parseColor("#1C1917"); textSize = 28f }

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val padL = 36f; val padR = 16f; val padT = 16f; val padB = 28f
        val plotW = (width - padL - padR).coerceAtLeast(1f)
        val plotH = (height - padT - padB).coerceAtLeast(1f)
        val mins = points.flatMap { listOf(it.bed, it.wake) } + listOf(goalBed, currentBed)
        val minY = (mins.minOrNull() ?: 0) - 30
        val maxY = (mins.maxOrNull() ?: 1) + 30
        fun x(day: Int) = padL + day.toFloat() / totalDays.coerceAtLeast(1) * plotW
        fun y(m: Int) = padT + plotH - (m - minY).toFloat() / (maxY - minY).coerceAtLeast(1) * plotH

        canvas.drawLine(padL, y(currentBed), padL + plotW, y(currentBed), currentPaint)
        canvas.drawLine(padL, y(goalBed), padL + plotW, y(goalBed), goalPaint)
        canvas.drawPath(smooth(points.map { x(it.day) to y(it.bed) }), bedPaint)
        canvas.drawPath(smooth(points.map { x(it.day) to y(it.wake) }), wakePaint)
        val xn = x(nowDay.coerceIn(0, totalDays))
        canvas.drawLine(xn, padT, xn, padT + plotH, nowPaint)
        canvas.drawText("Now", xn + 6f, padT + 24f, label)
        canvas.drawText("Goal bed", padL + 4f, y(goalBed) - 6f, label)
        canvas.drawText("Current bed", padL + 4f, y(currentBed) - 6f, label)
    }

    private fun smooth(pts: List<Pair<Float, Float>>): Path {
        val path = Path()
        if (pts.isEmpty()) return path
        path.moveTo(pts[0].first, pts[0].second)
        for (i in 0 until pts.lastIndex) {
            val p0 = pts[(i - 1).coerceAtLeast(0)]
            val p1 = pts[i]
            val p2 = pts[i + 1]
            val p3 = pts[(i + 2).coerceAtMost(pts.lastIndex)]
            val c1x = p1.first + (p2.first - p0.first) / 6f
            val c1y = p1.second + (p2.second - p0.second) / 6f
            val c2x = p2.first - (p3.first - p1.first) / 6f
            val c2y = p2.second - (p3.second - p1.second) / 6f
            path.cubicTo(c1x, c1y, c2x, c2y, p2.first, p2.second)
        }
        return path
    }

    companion object {
        fun demo(): List<Point> {
            val n = 28
            val fromBed = 22 * 60
            val toBed = 22 * 60
            val fromWake = 10 * 60
            val toWake = 7 * 60
            return (0..n).map { d ->
                val t = d / n.toDouble()
                val e = 1 - (1 - t) * (1 - t)
                Point(d, lerp(fromBed, toBed, e), lerp(fromWake, toWake, e))
            }
        }

        private fun lerp(a: Int, b: Int, t: Double): Int {
            val v = a + (b - a) * t
            return (v / 5.0).roundToInt() * 5
        }
    }
}
