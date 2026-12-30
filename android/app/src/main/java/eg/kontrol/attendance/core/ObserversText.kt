package eg.kontrol.attendance.core

/**
 * صياغة أسماء الملاحظين وتجميعها للعرض والتقارير.
 * التوزيع في التطبيق: ملاحظان لكل لجنة، ويُكتبان يدوياً، ولكل يوم توزيعه المستقل.
 */
object ObserversText {

    const val PER_COMMITTEE = 2

    fun label(committee: Int): String = if (committee > 0) "لجنة $committee" else "بدون لجنة"

    /** «أ. محمد — أ. سامي» أو «—» إن لا يوجد. */
    fun pair(names: List<String>?): String {
        val clean = (names ?: emptyList()).map { it.trim() }.filter { it.isNotEmpty() }
        return if (clean.isEmpty()) "—" else clean.joinToString(" — ")
    }

    /** أسطر جاهزة للعرض: (عنوان اللجنة، أسماء الملاحظين). */
    fun lines(assignments: Map<Int, List<String>>): List<Pair<String, String>> =
        assignments.entries
            .filter { entry -> entry.value.any { it.isNotBlank() } }
            .sortedBy { it.key }
            .map { label(it.key) to pair(it.value) }

    /** كم لجنة اكتمل فيها ملاحظان اثنان. */
    fun completed(assignments: Map<Int, List<String>>, committees: List<Int>): Int =
        committees.count { committee ->
            (assignments[committee] ?: emptyList()).count { it.isNotBlank() } >= PER_COMMITTEE
        }

    /** كم لجنة لها ملاحظ واحد على الأقل. */
    fun assigned(assignments: Map<Int, List<String>>, committees: List<Int>): Int =
        committees.count { committee ->
            (assignments[committee] ?: emptyList()).any { it.isNotBlank() }
        }

    /** نص التقرير: سطر لكل لجنة. */
    fun toText(assignments: Map<Int, List<String>>): String {
        val rows = lines(assignments)
        if (rows.isEmpty()) return "لم تُكتب أسماء الملاحظين."
        return rows.joinToString("\n") { (committee, names) -> "$committee: $names" }
    }

    /** سطر مختصر لعرضه في القوائم: أول لجنتين ثم عدد الباقي. */
    fun shortLine(assignments: Map<Int, List<String>>, max: Int = 2): String {
        val rows = lines(assignments)
        if (rows.isEmpty()) return "لم تُكتب أسماء الملاحظين"
        val head = rows.take(max).joinToString(" • ") { (committee, names) -> "$committee: $names" }
        val rest = rows.size - max
        return if (rest > 0) "$head  (+$rest لجنة)" else head
    }
}
