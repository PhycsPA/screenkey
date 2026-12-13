package app.screenkey.android

import android.app.admin.DevicePolicyManager
import android.content.ComponentName
import android.content.Intent
import android.os.Bundle
import android.widget.Button
import android.widget.EditText
import android.widget.TextView
import androidx.appcompat.app.AppCompatActivity
import java.net.HttpURLConnection
import java.net.URL
import org.json.JSONObject

class MainActivity : AppCompatActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_main)
        val status = findViewById<TextView>(R.id.status)
        val graph = findViewById<ScheduleGraphView>(R.id.graph)
        status.text = "Keyholder Philos · API ${BuildConfig.ACCOUNT_API}\nFree-tier host may sleep; first request can take about a minute."
        graph.points = ScheduleGraphView.demo()
        graph.totalDays = 28
        graph.nowDay = 0
        requestDeviceAdmin()

        findViewById<Button>(R.id.join).setOnClickListener {
            val code = findViewById<EditText>(R.id.linkCode).text.toString().trim()
            if (code.isEmpty()) {
                status.text = "Enter the link code shown on the PC after Link account."
                return@setOnClickListener
            }
            status.text = "Joining…"
            Thread {
                val result = join(code)
                runOnUiThread {
                    status.text = result.message
                    result.graph?.let { applyGraph(graph, it) }
                }
            }.start()
        }
    }

    private fun requestDeviceAdmin() {
        val dpm = getSystemService(DEVICE_POLICY_SERVICE) as DevicePolicyManager
        val admin = ComponentName(this, ScreenKeyDeviceAdminReceiver::class.java)
        if (dpm.isAdminActive(admin)) return
        startActivity(Intent(DevicePolicyManager.ACTION_ADD_DEVICE_ADMIN).apply {
            putExtra(DevicePolicyManager.EXTRA_DEVICE_ADMIN, admin)
            putExtra(
                DevicePolicyManager.EXTRA_ADD_EXPLANATION,
                "ScreenKey Android stays harder to remove until you deactivate this in Settings."
            )
        })
    }

    private fun applyGraph(view: ScheduleGraphView, json: JSONObject) {
        val arr = json.optJSONArray("points") ?: return
        val pts = ArrayList<ScheduleGraphView.Point>()
        for (i in 0 until arr.length()) {
            val p = arr.getJSONObject(i)
            pts.add(ScheduleGraphView.Point(p.getInt("day"), p.getInt("bed"), p.getInt("wake")))
        }
        view.totalDays = json.optInt("totalDays", pts.size.coerceAtLeast(1))
        view.goalBed = json.optInt("goalBed", view.goalBed)
        view.currentBed = json.optInt("currentBed", view.currentBed)
        view.points = pts
        view.invalidate()
    }

    private data class JoinResult(val message: String, val graph: JSONObject?)

    private fun join(code: String): JoinResult {
        return try {
            val url = URL("${BuildConfig.ACCOUNT_API}/v1/accounts/join")
            val conn = (url.openConnection() as HttpURLConnection).apply {
                requestMethod = "POST"
                setRequestProperty("Content-Type", "application/json")
                doOutput = true
                connectTimeout = 20000
                readTimeout = 20000
            }
            val body = JSONObject()
                .put("linkCode", code)
                .put("deviceName", "Android")
                .put("platform", "android")
                .toString()
            conn.outputStream.use { it.write(body.toByteArray()) }
            val text = (if (conn.responseCode in 200..299) conn.inputStream else conn.errorStream)
                ?.bufferedReader()?.readText().orEmpty()
            if (conn.responseCode !in 200..299) {
                return JoinResult("Join failed (${conn.responseCode}). Deploy the API first.\n$text", null)
            }
            val token = JSONObject(text).optString("token")
            val graph = fetchGraph(token)
            JoinResult("Joined the same ScreenKey account.", graph)
        } catch (ex: Exception) {
            JoinResult("Cannot reach ${BuildConfig.ACCOUNT_API}. ${ex.message}", null)
        }
    }

    private fun fetchGraph(token: String): JSONObject? {
        if (token.isEmpty()) return null
        val conn = (URL("${BuildConfig.ACCOUNT_API}/v1/accounts/me/graph").openConnection() as HttpURLConnection).apply {
            setRequestProperty("Authorization", "Bearer $token")
            connectTimeout = 20000
            readTimeout = 20000
        }
        if (conn.responseCode !in 200..299) return null
        return JSONObject(conn.inputStream.bufferedReader().readText())
    }
}
