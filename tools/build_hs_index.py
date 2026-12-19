"""Build a compact search index, not a duty table, from SARS Schedule 1 Part 1.
Source: https://www.sars.gov.za/wp-content/uploads/Legal/SCEA1964/Legal-LPrim-CE-Sch1P1Chpt1-to-99-Schedule-No-1-Part-1-Chapters-1-to-99.pdf
Usage: python tools/build_hs_index.py obj/hs.pdf  (requires PyMuPDF)
"""
import re
import sys
from pathlib import Path
import pymupdf

def rows(document):
    # The tariff table is rotated. First coordinate is the printed row;
    # second axis runs from the code (803) down to duty rates (under 365).
    for page in document:
        words = page.get_text("words")
        if not any(w[4] == "Subheading" for w in words):
            continue
        row = None
        for x, _, _, y, word, *_ in words:
            if x < 40:
                continue
            if y > 795 and re.fullmatch(r"\d\d\.\d\d|\d{4}(?:\.\d{1,2}){1,2}", word):
                if row:
                    yield row
                row = [word.replace(".", ""), False, []]
            elif row and 712 < y < 731 and word.isdigit():
                row[1] = True  # check digit marks a declarable row
            elif row and 410 < y < 706:
                row[2].append(word)
        if row:
            yield row

def build(source):
    names = {}
    path = []
    with pymupdf.open(source) as document:
        for code, leaf, words in rows(document):
            depth = 0
            while words and words[0] == "-":
                depth += 1
                words.pop(0)
            if not words:
                continue
            label = " ".join(words).rstrip(":;. ")
            # Short search hints only; avoid carrying full technical notes.
            if len(label) > 80:
                label = label[:80].rsplit(" ", 1)[0] + "…"
            path = path[:depth] + [label]
            if leaf and len(code) in (6, 8):
                names[code] = " / ".join(dict.fromkeys(path))
    if len(names) < 6000 or "010611" not in names:
        raise ValueError("Unexpected schedule layout; inspect the source before rebuilding.")
    target = Path(__file__).resolve().parents[1] / "src/CorridorSync.Application/Compliance/hs.tsv"
    target.write_text("".join(f"{k}\t{v}\n" for k,v in sorted(names.items())), encoding="utf8")
    print(f"Indexed {len(names)} tariff lines")

if __name__ == "__main__":
    build(sys.argv[1])
