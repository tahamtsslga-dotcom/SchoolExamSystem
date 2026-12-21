package ir.schoolexam.school_exam

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.Service
import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.PixelFormat
import android.hardware.display.DisplayManager
import android.hardware.display.VirtualDisplay
import android.media.ImageReader
import android.media.projection.MediaProjection
import android.media.projection.MediaProjectionManager
import android.os.Build
import android.os.Handler
import android.os.HandlerThread
import android.os.IBinder
import android.util.Base64
import io.flutter.plugin.common.EventChannel
import java.io.ByteArrayOutputStream

// ===== Sink مشترک EventChannel =====
// فریم‌ها و وضعیت اشتراک صفحه به Dart ارسال می‌شوند.
// کلاس نام‌دار است چون نوع object ناشناس در مرز کلاس نرمالایز نمی‌شود.
class FrameSink : EventChannel.StreamHandler {
    @Volatile var sink: EventChannel.EventSink? = null
    fun sendFrame(map: Map<String, Any?>) { sink?.success(map) }
    fun sendStatus(status: String) { sink?.success(mapOf("status" to status)) }
    override fun onListen(arguments: Any?, events: EventChannel.EventSink?) { sink = events }
    override fun onCancel(arguments: Any?) { sink = null }
}

// ===== سرویس پیش‌زمینه اشتراک صفحه =====
// مجوز رسمی MediaProjection گرفته شده است (دیالوگ سیستمی اندروید).
// فریم‌ها فقط در صورت تغییر محسوس و با فاصله حداقل ~۱٫۵ ثانیه فشرده و ارسال می‌شوند
// تا مصرف پهنای باند و CPU بهینه باشد (ارسال تصویر خام ممنوع).
class ScreenShareService : Service() {

    companion object {
        private const val CHANNEL_ID = "screen_share"
        private const val NOTIF_ID = 42
        private const val MAX_WIDTH = 720
        private const val JPEG_QUALITY = 55
        private const val CAPTURE_INTERVAL_MS = 400L   // نرخ نمونه‌برداری؛ ارسال کمتر از این است
        private const val SEND_INTERVAL_MS = 1500L     // حداقل فاصله ارسال واقعی

        val framesSink = FrameSink()
    }

    private var projection: MediaProjection? = null
    private var virtualDisplay: VirtualDisplay? = null
    private var imageReader: ImageReader? = null
    private var captureThread: HandlerThread? = null
    private var captureHandler: Handler? = null
    private var lastSentAt = 0L
    private var lastFrameGeneration = 0

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        val resultCode = intent?.getIntExtra("resultCode", Int.MIN_VALUE) ?: Int.MIN_VALUE
        @Suppress("DEPRECATION")
        val data = intent?.getParcelableExtra<android.content.Intent>("data")
        if (resultCode == Int.MIN_VALUE || data == null) {
            stopSelf()
            return START_NOT_STICKY
        }

        // thread جداگانه برای ضبط و فشرده‌سازی — رشته UI اشغال نمی‌شود
        captureThread = HandlerThread("ScreenCapture").also { it.start() }
        captureHandler = Handler(captureThread!!.looper)

        startForeground(NOTIF_ID, buildNotification())

        val mgr = getSystemService(MEDIA_PROJECTION_SERVICE) as MediaProjectionManager
        projection = mgr.getMediaProjection(resultCode, data)
        projection?.registerCallback(object : MediaProjection.Callback() {
            override fun onStop() {
                // کاربر یا سیستم اشتراک را متوقف کرد — وضعیت به Dart و سپس سرور گزارش می‌شود
                framesSink.sendStatus("stopped")
                cleanup()
                stopSelf()
            }
        }, captureHandler)

        val metrics = resources.displayMetrics
        val width = metrics.widthPixels
        val height = metrics.heightPixels
        imageReader = ImageReader.newInstance(width, height, PixelFormat.RGBA_8888, 2)
        imageReader?.setOnImageAvailableListener({ reader ->
            val now = System.currentTimeMillis()
            if (now - lastSentAt < SEND_INTERVAL_MS) {
                // آهنگ ارسال کنترل می‌شود — فریم‌های میانی دور ریخته می‌شوند
                reader.acquireLatestImage()?.close()
                return@setOnImageAvailableListener
            }
            val image = reader.acquireLatestImage() ?: return@setOnImageAvailableListener
            try {
                val buffer = image.planes[0].buffer
                val bitmap = Bitmap.createBitmap(image.width, image.height, Bitmap.Config.ARGB_8888)
                    .also { it.copyPixelsFromBuffer(buffer) }

                // تغییر محسوس؟ — جلوگیری از ارسال تصویر ثابت و غیرضروری
                if (bitmap.generationId != lastFrameGeneration) {
                    lastFrameGeneration = bitmap.generationId
                    lastSentAt = now
                    sendFrame(bitmap)
                }
            } catch (e: Exception) {
                // خطای فریم تکی نباید سرویس را بیندازد
            } finally {
                image.close()
            }
        }, captureHandler)

        virtualDisplay = projection?.createVirtualDisplay(
            "SchoolExamScreen",
            width, height, metrics.densityDpi,
            DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR,
            imageReader!!.surface, null, captureHandler
        )

        // حلقه نگه‌دارنده — ImageReader با رویداد فریم کار می‌کند
        captureHandler?.postDelayed(object : Runnable {
            override fun run() {
                captureHandler?.postDelayed(this, CAPTURE_INTERVAL_MS)
            }
        }, CAPTURE_INTERVAL_MS)

        return START_NOT_STICKY
    }

    private fun sendFrame(bitmap: Bitmap) {
        try {
            val scaled = if (bitmap.width > MAX_WIDTH) {
                val ratio = MAX_WIDTH.toFloat() / bitmap.width
                val h = (bitmap.height * ratio).toInt()
                Bitmap.createScaledBitmap(bitmap, MAX_WIDTH, h, true)
            } else bitmap

            val baos = ByteArrayOutputStream()
            scaled.compress(Bitmap.CompressFormat.JPEG, JPEG_QUALITY, baos)
            val b64 = Base64.encodeToString(baos.toByteArray(), Base64.NO_WRAP)
            framesSink.sendFrame(mapOf(
                "data" to b64,
                "width" to scaled.width,
                "height" to scaled.height
            ))
        } catch (e: Exception) {
            // نادیده — فریم بعدی تلاش می‌کند
        }
    }

    private fun buildNotification(): Notification {
        val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            nm.createNotificationChannel(
                NotificationChannel(CHANNEL_ID, "اشتراک صفحه آزمون", NotificationManager.IMPORTANCE_LOW)
            )
        }
        val builder = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            Notification.Builder(this, CHANNEL_ID)
        } else {
            @Suppress("DEPRECATION") Notification.Builder(this)
        }
        return builder
            .setContentTitle("اشتراک صفحه آزمون فعال است")
            .setContentText("صفحه شما برای ناظر آزمون نمایش داده می‌شود.")
            .setSmallIcon(android.R.drawable.ic_menu_camera)
            .setOngoing(true)
            .build()
    }

    private fun cleanup() {
        try { virtualDisplay?.release() } catch (e: Exception) {}
        try { imageReader?.close() } catch (e: Exception) {}
        try { projection?.stop() } catch (e: Exception) {}
        virtualDisplay = null
        imageReader = null
        projection = null
    }

    override fun onDestroy() {
        cleanup()
        captureThread?.quitSafely()
        captureThread = null
        super.onDestroy()
    }
}
