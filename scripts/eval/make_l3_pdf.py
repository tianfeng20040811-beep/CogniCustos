"""Design 27 (fixture) and design 34, 5.6: the made-up lecture ABC123_L3.pdf, 3 pages in English.

Page 2 carries the two sentences design 27 checks evidence against and a paragraph broken across lines with a
hyphen; pages 1 and 3 each have at least five lecture sentences. Everything is invented.

    py make_l3_pdf.py <out.pdf>
"""
import sys
import pymupdf

PAGES = [
    ("ABC123 Lecture 3: Stacks and Queues (made-up demo)", [
        "This lecture introduces two linear data structures: the stack and the queue.",
        "Both keep items in a sequence, but they differ in which item leaves first.",
        "Choosing the right structure makes an algorithm simpler and often faster.",
        "We first look at the stack, then at the queue, and finally compare them.",
        "By the end you should be able to trace push, pop, enqueue and dequeue by hand.",
        "The tutorial for this week asks you to implement both with an array.",
    ]),
    ("Stacks", [
        "A stack is a last-in, first-out (LIFO) data structure.",
        "Push adds an item to the top; pop removes the top item.",
        "Peek returns the top item without removing it.",
        "",
        "The call stack keeps one frame for every function that has not yet re-",
        "turned, which is why very deep recursion can run out of memory before",
        "the program finishes.",
    ]),
    ("Queues", [
        "A queue is a first-in, first-out (FIFO) data structure.",
        "Enqueue adds an item at the back; dequeue removes the item at the front.",
        "A printer queue serves documents in the order they were sent.",
        "A circular buffer lets a fixed array hold a queue without moving items.",
        "Breadth-first search uses a queue to visit nodes level by level.",
        "Exercise: show the queue after enqueue 4, enqueue 7, dequeue, enqueue 2.",
    ]),
]


def main(out):
    doc = pymupdf.open()
    for title, lines in PAGES:
        page = doc.new_page(width=595, height=842)
        page.insert_text((56, 80), title, fontsize=18, fontname="helv")
        y = 120
        for line in lines:
            if line:
                page.insert_text((56, y), line, fontsize=12, fontname="helv")
            y += 20 if line else 12
    doc.set_metadata({"title": "ABC123 Lecture 3 (made-up demo)", "author": "", "subject": "", "keywords": "",
                      "creator": "", "producer": ""})
    doc.save(out, garbage=4, deflate=True)


if __name__ == "__main__":
    main(sys.argv[1])
