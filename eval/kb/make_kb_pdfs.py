"""Rebuilds the two made-up course plans of design 23, 7.3 (set b). Needs PyMuPDF (pip install pymupdf).

    python eval/kb/make_kb_pdfs.py eval/kb

The Chinese file uses PyMuPDF's built-in Droid Sans Fallback (Apache 2.0) and keeps only the characters used.
"""
import sys
import pymupdf

E = [
    "Course Plan ABC221 Systems Analysis. Lecturer: Dr Example. Venue: Hall B2. Week 1: Introduction to systems analysis. "
    "Week 2: Requirements elicitation. Week 3: Use case modelling.",
    "Assessment. Assignment 1 (20%) is due in week 6. Test 1 (15%) is in week 9. Group presentation (15%) is in week 13. "
    "Final exam: 50%.",
]
C = [
    "XYZ110 数据库原理 课程安排。讲师：讲师甲。地点：三号楼二层。第 1 周：绪论。第 2 周：关系模型。第 3 周：范式。",
    "考核方式。作业一占 10%，第 5 周交。期中小测在第 8 周，占 20%。小组汇报在第 12 周，占 10%。期末考试占 60%。",
]


def make(path, pages, chinese):
    doc = pymupdf.open()
    font = pymupdf.Font("china-s") if chinese else None
    for text in pages:
        page = doc.new_page()
        rect = pymupdf.Rect(60, 60, 540, 780)
        if chinese:
            page.insert_font(fontname="cs", fontbuffer=font.buffer)
            page.insert_textbox(rect, text, fontsize=13, fontname="cs")
        else:
            page.insert_textbox(rect, text, fontsize=13, fontname="helv")
    if chinese:
        doc.subset_fonts()
    doc.save(path, garbage=4, deflate=True)


if __name__ == "__main__":
    out = sys.argv[1] if len(sys.argv) > 1 else "."
    make(out + "/ABC221_course_plan.pdf", E, False)
    make(out + "/XYZ110_课程安排.pdf", C, True)
