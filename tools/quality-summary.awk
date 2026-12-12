# Count diagnostics, not unique lines. MSBuild repeats its diagnostics at the end.
function count_issue(level, kind, path,   key) {
    if (index(path, root "/") == 1) path = substr(path, length(root) + 2)
    key = level " " kind
    totals[key]++
    rows[key SUBSEP path]++
    files[path] = 1
    levels[level]++
}
match($0, /: (error|warning) [A-Za-z]+[0-9]+:|: warning WHITESPACE:/) {
    if (seen[$0]++) next
    path = substr($0, 1, RSTART - 1)
    split(substr($0, RSTART + 2, RLENGTH - 3), fields, " ")
    sub(/\([0-9,]+\)$/, "", path)
    kind = fields[2]
    if (kind == "WHITESPACE") {
        if (/formatting\. Insert /) kind = kind "/Insert"
        else if (/formatting\. Replace /) kind = kind "/Replace"
        else if (/formatting\. Delete /) kind = kind "/Delete"
    }
    count_issue(fields[1], kind, path)
    next
}
END {
    print "Число   Тип                               Файл"
    fflush()
    for (key in rows) {
        split(key, pair, SUBSEP)
        printf "%6d  %-32s  %s\n", rows[key], pair[1], pair[2] | "sort -rn"
    }
    close("sort -rn")
    print "Итого по типам"
    fflush()
    for (key in totals) printf "%6d  %s\n", totals[key], key | "sort -rn"
    close("sort -rn")
    for (path in files) n++
    printf "Ошибок: %d | Предупреждений: %d | Файлов с замечаниями: %d\n", levels["error"], levels["warning"], n
}
