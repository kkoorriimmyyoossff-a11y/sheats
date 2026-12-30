package eg.kontrol.attendance

import java.io.File

/** ينسخ ملف اختبار من resources إلى ملف مؤقت لأن القارئ يعمل على ملفات. */
object TestFiles {
    fun xlsx(name: String): File {
        val stream = TestFiles::class.java.classLoader!!.getResourceAsStream(name)
            ?: error("ملف الاختبار غير موجود في resources: $name")
        val temp = File.createTempFile("kontrol-test-", ".xlsx")
        temp.deleteOnExit()
        stream.use { input -> temp.outputStream().use { output -> input.copyTo(output) } }
        return temp
    }
}
