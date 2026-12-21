package ir.schoolexam.school_exam

import android.Manifest
import android.app.Activity
import android.content.ContentValues
import android.content.Intent
import android.content.pm.PackageManager
import android.media.projection.MediaProjectionManager
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.provider.MediaStore
import android.util.Base64
import io.flutter.embedding.android.FlutterActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.EventChannel
import io.flutter.plugin.common.MethodChannel

// ===== پل Dart ↔ اندروید =====
// - درخواست مجوز رسمی MediaProjection برای اشتراک صفحه (رضایت صریح کاربر)
// - ذخیره عکس سوال در گالری از طریق MediaStore
class MainActivity : FlutterActivity() {

    companion object {
        const val METHOD_CHANNEL = "ir.schoolexam.mobile/screenshare"
        const val FRAME_CHANNEL = "ir.schoolexam.mobile/frames"
        const val REQ_CONSENT = 1001
    }

    private var pendingStartResult: MethodChannel.Result? = null

    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {
        super.configureFlutterEngine(flutterEngine)

        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, METHOD_CHANNEL)
            .setMethodCallHandler { call, result ->
                when (call.method) {
                    "start" -> requestScreenShare(result)
                    "stop" -> {
                        stopService(Intent(this, ScreenShareService::class.java))
                        result.success(true)
                    }
                    "saveImage" -> {
                        val bytes = call.argument<ByteArray>("bytes")
                        val name = call.argument<String>("fileName") ?: "exam_${System.currentTimeMillis()}.png"
                        result.success(saveImageToGallery(bytes, name))
                    }
                    else -> result.notImplemented()
                }
            }

        // جریان فریم‌ها از سرویس اشتراک صفحه به Dart
        EventChannel(flutterEngine.dartExecutor.binaryMessenger, FRAME_CHANNEL)
            .setStreamHandler(ScreenShareService.framesSink)
    }

    // درخواست اشتراک صفحه: مجوز رسمی سیستم‌عامل — بدون رضایت کاربر شروع نمی‌شود
    private fun requestScreenShare(result: MethodChannel.Result) {
        pendingStartResult = result
        val mgr = getSystemService(MEDIA_PROJECTION_SERVICE) as MediaProjectionManager
        startActivityForResult(mgr.createScreenCaptureIntent(), REQ_CONSENT)
    }

    @Deprecated("Deprecated in Java")
    override fun onActivityResult(requestCode: Int, resultCode: Int, data: Intent?) {
        super.onActivityResult(requestCode, resultCode, data)
        if (requestCode != REQ_CONSENT) return
        val res = pendingStartResult
        pendingStartResult = null
        if (resultCode == Activity.RESULT_OK && data != null) {
            val svc = Intent(this, ScreenShareService::class.java)
                .putExtra("resultCode", resultCode)
                .putExtra("data", data)
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                startForegroundService(svc)
            } else {
                startService(svc)
            }
            ScreenShareService.framesSink.sendStatus("started")
            res?.success(true)
        } else {
            ScreenShareService.framesSink.sendStatus("denied")
            res?.success(false)
        }
    }

    // ذخیره تصویر در گالری (Pictures/SchoolExam) — سازگار با Scoped Storage
    private fun saveImageToGallery(bytes: ByteArray?, fileName: String): Boolean {
        if (bytes == null || bytes.isEmpty()) return false
        return try {
            val mime = if (fileName.endsWith(".png")) "image/png" else "image/jpeg"
            val values = ContentValues().apply {
                put(MediaStore.Images.Media.DISPLAY_NAME, fileName)
                put(MediaStore.Images.Media.MIME_TYPE, mime)
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                    put(MediaStore.Images.Media.RELATIVE_PATH, "Pictures/SchoolExam")
                }
            }
            val uri: Uri = contentResolver.insert(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, values)
                ?: return false
            contentResolver.openOutputStream(uri)?.use { it.write(bytes) } ?: return false
            true
        } catch (e: Exception) {
            false
        }
    }
}
