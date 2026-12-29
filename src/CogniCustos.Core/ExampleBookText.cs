namespace CogniCustos.Core;

/// <summary>The solved examples of <see cref="ExampleBook"/>: made-up sentences about a made-up calendar, none of them from a test. Made by bank/mkbook.py.</summary>
internal static class ExampleBookText
{
    // @key: the turn before. key|the new sentence|kind|what it leans on|plain sentence // plain sentence
    internal const string En = """
@card S: dinner with Zoe friday 7pm A: Put under To confirm: Fri 8 Jan, 19:00-20:00 dinner with Zoe.
@moved S: move yoga to thursday A: Done: "Yoga" is now on Thu 7 Jan, 18:00-19:00 (it was Wed 6 Jan).
@later S: push the project meeting back an hour A: Done: "Project meeting" is now on Tue 5 Jan, 15:00-16:00 (it was Tue 5 Jan, 14:00-15:00).
@when S: when is yoga A: That is this one: Wed 6 Jan, 18:00-19:00 Yoga.
@day S: whats on tuesday A: Tue 5 Jan: 1 entry in your calendar. - 14:00-15:00 Project meeting
@free S: am i free on thursday A: Thu 7 Jan: nothing in your calendar.
@freeweek S: when am i free next week A: Mon 4 Jan to Sun 10 Jan: 3 entries in your calendar. Days with nothing on: Mon 4 Jan, Thu 7 Jan, Sat 9 Jan, Sun 10 Jan.
@askday S: add swimming A: Which day is "swimming"?
@askhour S: swimming on thursday A: "swimming", Thu 7 Jan. What time? It can be all day for now.
@towhen S: can we move yoga A: "Yoga" is on Wed 6 Jan, 18:00-19:00 now. When should it move to?
@tasks S: what do i still have to do A: 1 task is not done yet: - Fri 8 Jan, due: Essay draft
@share S: how much is the lab test A: 10%. The material says: "Lab test 10%".
@week S: what is in week 9 A: For week 9 the material says: "Week 9 genes, Essay due".
@late S: what if the essay is late A: 5% a day. The material says: "Late work: 5% per day".
@parts S: how many parts does BIO110 have A: 3: Lab test (10%), Essay (30%), Final (60%).
@app S: how do reminders work A: From the guide topic "Reminders": a card comes up 15 minutes before an entry.
@text S: tell Zoe i cant make it on friday A: Hi Zoe, I can't make it on Friday.
@mail S: write to Dr. Kaur that i am ill A: Dear Dr. Kaur, I am ill and cannot come to class on Tuesday. Best regards
@know S: what is a cell A: A cell is the smallest living part of a body.
@sad S: i failed my driving test A: Oh no, that is hard.
@drop S: delete yoga A: 1 calendar entry matches "Yoga": - Yoga Wed 6 Jan, 18:00-19:00. Deleting is done on the Calendar page. I have not deleted anything.
@plan S: make a study plan for my final A: Planned 4 Jan-17 Jan: Final; 5 blocks, 7.5 h in all.
@clash S: would yoga on tuesday at 2 work A: If so, "Yoga" would be on Tue 5 Jan, 14:00-15:00. Project meeting is on at that time. The calendar is not changed.
card|nice, dinner with zoe and max then|order|dinner with Zoe|Rename dinner with Zoe to dinner with Zoe and Max.
card|bring her sister along|order|dinner with Zoe|Rename dinner with Zoe to dinner with Zoe and her sister.
card|max is joining us|order|dinner with Zoe|Rename dinner with Zoe to dinner with Zoe and Max.
card|invite max as well|order|dinner with Zoe|Rename dinner with Zoe to dinner with Zoe and Max.
card|its a birthday dinner actually|order|dinner with Zoe|Rename dinner with Zoe to birthday dinner with Zoe.
card|she can only make it at 8|order|dinner with Zoe|Move dinner with Zoe to 8.
card|hmm 8 would be better|order|dinner with Zoe|Move dinner with Zoe to 8.
card|half past 7|order|dinner with Zoe|Move dinner with Zoe to half past 7.
card|till around 10 i guess|order|dinner with Zoe|Make dinner with Zoe end at 10.
card|we need more like 3 hours|order|dinner with Zoe|Make dinner with Zoe 3 hours long.
card|how long did you give it|ask|dinner with Zoe|How long is dinner with Zoe?
card|when does that finish|ask|dinner with Zoe|When does dinner with Zoe end?
card|how long til that|ask|dinner with Zoe|How long until dinner with Zoe?
card|how much time do i have before it starts|ask|dinner with Zoe|How long until dinner with Zoe?
card|what day is that again|ask|dinner with Zoe|When is dinner with Zoe?
card|anything else that evening?|ask|Fri 8 Jan evening|What is on friday evening?
card|does it clash with something|ask|dinner with Zoe|Does dinner with Zoe clash with anything?
card|i need to leave at 6 to get there|order|dinner with Zoe|Add leave for dinner with Zoe on friday at 6 pm.
card|it takes half an hour to get there, when should i go|ask|dinner with Zoe|Dinner with Zoe is half an hour away. When do I have to leave?
card|and before that i have to pick up a cake|order|dinner with Zoe|Add pick up a cake on friday.
card|then a film at 9|order|dinner with Zoe|Add film on friday at 9 pm.
card|put the address in, 12 mill road|order|dinner with Zoe|Set the place of dinner with Zoe to 12 mill road.
card|its at her place|order|dinner with Zoe|Set the place of dinner with Zoe to her place.
card|no scrap that|order|dinner with Zoe|Drop the card dinner with Zoe.
card|she just cancelled on me|order|dinner with Zoe|Drop the card dinner with Zoe.
card|yes thats right|chat||
card|she is always late|chat|dinner with Zoe|
card|remind me an hour before|order|dinner with Zoe|Remind me an hour before.
card|same thing the week after|order|dinner with Zoe|Add dinner with Zoe on friday 15 january at 7 pm.
card|let her know|text|dinner with Zoe|Write a message to Zoe: dinner is on Friday at 7 pm.
moved|leave it where it was|order|Yoga|Undo the last change.
moved|on second thought wednesday was fine|order|Yoga|Undo the last change.
moved|keep it on wednesday after all|order|Yoga|Undo the last change.
moved|did that work|ask|Yoga|When is Yoga?
moved|so when is it now|ask|Yoga|When is Yoga?
moved|is it still at 6|ask|Yoga|When is Yoga?
moved|is anything else on then|ask|Yoga|Does Yoga clash with anything?
moved|and the meeting too|order|Project meeting|Move Project meeting to thursday.
moved|same for the project meeting|order|Project meeting|Move Project meeting to thursday.
moved|and make it an hour later|order|Yoga|Move Yoga an hour later.
moved|which means wednesday is empty now?|ask|Wed 6 Jan|What is on wednesday?
moved|tell the others|text|Yoga|Write a message to the others: yoga is now on Thursday at 6 pm.
later|sorry i meant half an hour|order|Project meeting|Move Project meeting half an hour earlier.
later|does that run into yoga|ask|Project meeting|Does Project meeting clash with anything?
later|so i'll be done by 4|ask|Project meeting|When does Project meeting end?
when|too late for me, morning would be better|order|Yoga|Move Yoga to the morning.
when|can i go an hour earlier|order|Yoga|Move Yoga an hour earlier.
when|how long until then|ask|Yoga|How long until Yoga?
when|it takes me 15 minutes to walk there, so i leave at?|ask|Yoga|Yoga is 15 minutes away. When do I have to leave?
when|what do i have right after|ask|Yoga|What comes after Yoga?
when|whats before it|ask|Yoga|What is on wednesday before 18:00?
when|write studio 2 next to it|order|Yoga|Set the place of Yoga to studio 2.
when|i cant go that day|chat|Yoga|
when|ill skip it this time|order|Yoga|Delete Yoga.
day|move that one to the evening|order|Project meeting|Move Project meeting to the evening.
day|what about the day after|ask|Tue 5 Jan|What is on wednesday?
day|and before that?|ask|Tue 5 Jan before Project meeting|Am I free on tuesday before 14:00?
day|could i squeeze in lunch at 1|order|Tue 5 Jan|Add lunch on tuesday at 1 pm.
day|i work till 5 that day, so put the meeting after|order|Project meeting|Move Project meeting to 5 pm.
day|great, coffee with max at 11 then|order|Tue 5 Jan|Add coffee with max on tuesday at 11.
day|laundry at 8 then|order|Tue 5 Jan|Add laundry on tuesday at 8 pm.
day|is that all|ask|Tue 5 Jan|What is on tuesday?
free|ok gym at 7|order|Thu 7 Jan|Add gym on thursday at 7 pm.
free|then ill do the essay draft 2 to 4|order|Thu 7 Jan|Add work on the essay draft on thursday from 2 to 4 pm.
free|and friday?|ask|Fri 8 Jan|What is on friday?
free|what about the evening|ask|Thu 7 Jan|What is on thursday evening?
freeweek|thursday then, 2 hours in the morning for the essay|order|Thu 7 Jan|Add work on the essay draft on thursday morning, 2 hours.
freeweek|saturday sounds good, 10am hike|order|Sat 9 Jan|Add hike on saturday at 10 am.
freeweek|which of those is a weekend|ask|days with nothing on|Which of the free days are on the weekend?
askday|the 9th|order|swimming|Add swimming on the 9th.
askday|whenever im free|ask|swimming|When am I free this week?
askday|not sure yet, forget it|order|swimming|Drop the card swimming.
askhour|after class so like 5|order|swimming|Add swimming on thursday at 5 pm.
askhour|same time as yoga|order|swimming|Add swimming on thursday at 18:00.
askhour|dunno yet|order|swimming|Add swimming on thursday, all day.
askhour|right after lunch|order|swimming|Add swimming on thursday at 1 pm.
towhen|whenever theres space on friday|ask|Yoga|When am I free on friday?
towhen|the day after, same time|order|Yoga|Move Yoga to thursday.
towhen|actually dont|chat|Yoga|
tasks|the essay one is done|order|Essay draft|Mark Essay draft as done.
tasks|just handed it in|order|Essay draft|Mark Essay draft as done.
tasks|ticked off, yay|order|Essay draft|Mark Essay draft as done.
tasks|can i get 2 more days for that|order|Essay draft|Move Essay draft 2 days later.
tasks|she gave us till monday|order|Essay draft|Move Essay draft to monday.
tasks|ill work on it sunday 9 to 12|order|Essay draft|Add work on the essay draft on sunday from 9 to 12.
tasks|put it on saturday morning 10 to 1|order|Essay draft|Add work on the essay draft on saturday from 10 to 1.
tasks|need about 3 hours for that, tomorrow night|order|Essay draft|Add work on the essay draft tomorrow night, 3 hours.
tasks|how many days left|ask|Essay draft|How many days until Essay draft?
tasks|which one should i start with|ask||What is still to do?
|anything left for me to finish|ask||What is still to do?
|what havent i done yet|ask||What is still to do?
|what can i cross off my list|ask||What is still to do?
|what should i work on this evening|ask||What is still to do?
|where do i start, so much to do|ask||What is still to do?
|did i finish everything for this week|ask||What is still to do?
|essay draft finally handed in|order|Essay draft|Mark Essay draft as done.
|returned the book just now|order||Mark return the book as done.
|the deadline for the essay draft moved to the 11th|order|Essay draft|Move Essay draft to the 11th.
|essay got extended by a week|order|Essay draft|Move Essay draft a week later.
|i want to get the essay draft done early|chat|Essay draft|
|need to hand in the form by thursday noon|order||Add a task: hand in the form, due thursday at noon.
|am i double booked wednesday if i work 5 to 9|ask||Am I free on wednesday from 5 pm to 9 pm?
|would i be busy if they put the talk on tuesday at 2|ask||Am I free on tuesday at 2 pm?
|max asks if tuesday 2pm works for me|ask||Am I free on tuesday at 2 pm?
|the yoga place wants to know if thursday at 5 is ok|ask|Yoga|Would Yoga on thursday at 5 pm clash with anything?
|work finishes at 5 on wednesday, do i have anything after|ask||What is on wednesday after 5 pm?
|class is over at 1 tuesday, then what|ask||What is on tuesday after 1 pm?
|got time for a coffee on tuesday?|ask||Am I free on tuesday?
|have to see the bank person sometime next week, they are there mon and wed|order||Add see the bank person next week.
|im away the 10th to the 12th|order||Add away from the 10th to the 12th, all day.
|keep saturday clear for me|order||Add keep free on saturday, all day.
|can yoga be earlier|order|Yoga|Move Yoga earlier.
|need a nap, wake me at 6|order||Add wake up today at 6 pm.
|call with the landlord in 20 min|order||Add call with the landlord in 20 minutes.
|pencil in max sunday 11ish|order||Add max on sunday at 11.
|whens the next free evening|ask||When am I free in the evening this week?
|i keep mixing up tuesdays meeting time|ask|Project meeting|When is Project meeting?
|where do i have to be on tuesday|ask||What is on tuesday?
|i messed up, yoga is at 5 not 6|order|Yoga|Move Yoga to 5 pm.
|swap yoga and the project meeting|order|Yoga|Move Yoga to tuesday at 14:00. // Move Project meeting to wednesday at 18:00.
|push everything on tuesday back an hour|order||Move everything on tuesday an hour later.
|note that the meeting room changed to b12|order|Project meeting|Set the place of Project meeting to b12.
|yoga teacher says come 10 minutes early|chat|Yoga|
|tuesdays meeting is on zoom now|order|Project meeting|Set the place of Project meeting to zoom.
|do i have to pass the lab test to pass the course|ask||Does the plan of BIO110 say anything about having to pass the Lab test?
|what if i dont do the essay at all, would i still pass|ask|Essay|Can I still pass without the Essay?
|how bad is it if i miss the lab test|ask|Lab test|How much is Lab test worth?
|how many tests do i have left|ask||How many tests are in the plan of BIO110?
|i got 6 out of 10 in the lab test, how does that look|ask|Lab test|With 6 out of 10 for Lab test, how many marks is that?
|when are we doing genes|ask||Which week is genes?
|i was ill in week 4, what did i miss|ask|week 4|What is in week 4?
|is the final open book|ask|Final|Does the plan of BIO110 say anything about an open book in the Final?
|who do i write to about the marking|ask||Who teaches BIO110?
share|and what is on it|ask|Lab test|What does the Lab test cover?
share|when is that|ask|Lab test|When is Lab test?
share|what do i need in the rest to get 80|ask||What do I need in the Final to get 80 overall?
share|is it more than the essay|ask|Lab test|Which is worth more, Lab test or Essay?
week|and the week after that|ask|week 9|What is in week 10?
week|is that before the final|ask|week 9|Which comes first, Essay or Final?
late|and if its 3 days|ask|Essay|How much do I lose for 3 days late?
late|does that count weekends too|ask|Late work|Does the plan of BIO110 say anything about weekends for late work?
parts|which of them is the biggest|ask||Which is worth more, Lab test, Essay or Final?
parts|when are they|ask||When are Lab test, Essay and Final?
|can this thing see my instagram|app||Can this program see my Instagram?
|do you listen to me all the time|app||Does this program listen all the time?
|the card went away too fast|app||How long do reminder cards stay in this program?
|i ticked the wrong task by accident|app||How do I get back a task that I marked as done in this program?
|i pressed ignore by mistake|app||How do I get back a card that I ignored in this program?
|everything is in chinese, how do i change it|app||How do I change the language of this program?
|its so slow today|app||Why is this program slow?
|i dont like the dark look|app||How do I change the colours of this program?
app|can i make them come earlier|app|reminders|How do I make reminders come earlier in this program?
app|they are too loud|app|reminders|How do I turn off the sound of reminders in this program?
text|dont mention friday|text|the message to Zoe|Change the message to Zoe: do not mention Friday.
text|say sorry too|text|the message to Zoe|Change the message to Zoe: say sorry too.
text|warmer please|text|the message to Zoe|Change the message to Zoe: make it warmer.
text|that sounds rude|text|the message to Zoe|Change the message to Zoe: make it more polite.
text|too long|text|the message to Zoe|Change the message to Zoe: make it shorter.
text|and tell her i will pay for the tickets|text|the message to Zoe|Change the message to Zoe: say that I will pay for the tickets.
text|send it|outside|the message to Zoe|Send the message to Zoe.
mail|add that i have a doctors letter|text|the mail to Dr. Kaur|Change the mail to Dr. Kaur: say that I have a doctor's letter.
mail|make it sound less stiff|text|the mail to Dr. Kaur|Change the mail to Dr. Kaur: make it less stiff.
|help me turn down zoes invitation|text||Write a message to Zoe: I can't come, thank you for inviting me.
|how do i tell max im not coming|text||Write a message to Max: I'm not coming.
know|why does that matter|know|a cell|Why do cells matter?
know|simpler please|know|a cell|Explain in simpler words what a cell is.
know|like im five|know|a cell|Explain what a cell is to a five-year-old.
know|give me an example|know|a cell|Give an example of a cell.
sad|they asked about parking and i froze|chat||
sad|teach me how to park then|know||Explain how to park a car.
sad|whatever, what do i have tomorrow|ask||What is on tomorrow?
sad|should i try again|know|the driving test|Should I try the driving test again?
drop|yes im sure|order|Yoga|Delete Yoga.
drop|do it|order|Yoga|Delete Yoga.
drop|oh leave it then|chat|Yoga|
plan|only in the mornings|order|the study plan|Make a study plan for my final, only in the mornings.
plan|thats too much|chat|the study plan|
plan|when is the first one|ask|the study plan|When is the first block of the study plan?
clash|ok do it anyway|order|Yoga|Move Yoga to tuesday at 2 pm.
clash|then 4|order|Yoga|Move Yoga to tuesday at 4 pm.
@task S: remind me to pay the rent by friday A: Put under To confirm: New task "pay the rent" (short-term), due Fri 8 Jan. It is added to your tasks only after you confirm it.
@two S: gym tomorrow at 7 pm and lunch with max at 1 A: Put under To confirm: Tue 5 Jan, 19:00-20:00 gym. / Put under To confirm: Tue 5 Jan, 13:00-14:00 lunch with max.
@next S: whats next A: The nearest is: Tue 5 Jan, 14:00-15:00 Project meeting.
@score S: i got 14 out of 20 in the lab test A: 14 out of 20 in the Lab test is 7 of its 10 marks. This is worked out from the plan.
@need S: what do i need in the final to get 70 A: For 70 overall it depends on the other parts: - 80 on average there: 63 out of 100 in the Final. This is worked out from the plan.
@half S: swimming on thursday at 8 A: Is "at 8" in the morning or the afternoon?
@noname S: thursday at 5 pm A: What should I call it?
@trip S: im away from the 10th to the 12th A: "away" runs from 10 January to 12 January, 3 days in all. Add an entry for every day, or for only one of them?
@ticked S: the essay draft is done A: Put under To confirm: Complete task: Essay draft. It is marked done only after you confirm it.
@wkend S: whats on this weekend A: Sat 9 Jan, Sun 10 Jan: nothing in your calendar.
|viva practice thurs 3 to 4 in room 2.11|order||Add viva practice on thurs from 3 to 4 at room 2.11.
|got invited to a wedding on the 16th, starts at noon|order||Add wedding on the 16th at noon.
|my train leaves sunday 6.40am|order||Add train on sunday at 6.40 am.
|driving lesson every monday at 4|order||Add driving lesson every monday at 4.
|remind me to call grandma tonight around 8|order||Add call grandma tonight at 8.
|dont let me forget the library fee, its due on the 12th|order||Add a task: pay the library fee, due the 12th.
|the rent has to be paid by friday|order||Add a task: pay the rent, due friday.
|i work at the bookshop this saturday 10 to 4|order||Add work at the bookshop on saturday from 10 to 4.
|theres a talk about robots at 5 on thursday in hall 3, put it in|order||Add talk about robots on thursday at 5 at hall 3.
|flight to kota kinabalu 2pm on the 11th, back on the 15th at 9am|order||Add flight to kota kinabalu on the 11th at 2pm. // Add flight back on the 15th at 9am.
|i have to hand in two things next week, the quiz sheet on tuesday and the photos on thursday|order||Add a task: quiz sheet, due tuesday. // Add a task: photos, due thursday.
|book club got set for the 20th 7pm|order||Add book club on the 20th at 7pm.
|can you block out friday afternoon so i can write|order||Add writing on friday afternoon.
|the landlord is coming to look at the heater tomorrow morning|order||Add landlord looks at the heater tomorrow morning.
|were meeting at zoes on saturday 5ish to cook|order||Add cook at Zoe's on saturday at 5.
|haircut booked, 14th, quarter past 3|order||Add haircut on the 14th at quarter past 3.
|i need an hour to pack on saturday|order||Add pack on saturday, 1 hour.
|put choir practice down for wed 7.30 pm till 9|order||Add choir practice on wed from 7.30 pm to 9 pm.
|movie with the housemates sat night, 9 till about half 11|order||Add movie with the housemates on sat from 9 pm to 11.30 pm.
|zumba tmr morning 7ish|order||Add zumba tmr at 7 am.
|breakfast w my brother on sunday 9.15|order||Add breakfast with my brother on sunday at 9.15.
|gonna play futsal with max thursday evening at half 8|order||Add futsal with max on thursday at 8.30 pm.
|interview for the tutor job on the 13th at 11 sharp, bring certificates|order||Add interview for the tutor job on the 13th at 11.
|my shift got confirmed: fri 2-10pm|order||Add shift on fri from 2pm to 10pm.
|ive signed up for the first aid course, 9 jan 9 to 5|order||Add first aid course on 9 jan from 9 to 5.
|exam for bio is on the 22nd in the morning, 9 to 11|order||Add bio exam on the 22nd from 9 to 11.
|we decided on sunday 4pm for the rehearsal at max's place|order||Add rehearsal on sunday at 4pm at max's place.
|note to self: buy printer paper before wednesday|order||Add a task: buy printer paper, due wednesday.
|i gotta submit the visa form in 3 days|order||Add a task: submit the visa form, due in 3 days.
|need to email the hostel by tonight|order||Add a task: email the hostel, due tonight.
|two hours of guitar on sunday afternoon please|order||Add guitar on sunday afternoon, 2 hours.
|grandpas 80th is on the 17th, all day thing|order||Add grandpa's 80th on the 17th, all day.
|public holiday on the 18th, no class|chat||
|my parents are in town from the 8th to the 10th|order||Add parents in town from the 8th to the 10th, all day.
|going camping friday to sunday|order||Add camping from friday to sunday, all day.
|pick up the parcel on the way home tomorrow|order||Add a task: pick up the parcel, due tomorrow.
|the plumber can only come between 1 and 3 on thursday|order||Add plumber on thursday from 1 to 3.
|call mum at 9 every sunday|order||Add call mum every sunday at 9.
|coffee?|chat||
|i should really start on the slides|chat||
|add revision for the final on saturday and sunday 10 to 12|order||Add revision for the final on saturday from 10 to 12. // Add revision for the final on sunday from 10 to 12.
|tomorrow 11 dentist, 1 lunch, 3 gym|order||Add dentist tomorrow at 11. // Add lunch tomorrow at 1. // Add gym tomorrow at 3.
|could you note down that my locker rental ends on the 30th|order||Add a task: locker rental ends, due the 30th.
|i promised zoe to help her move on saturday from 2|order||Add help Zoe move on saturday at 2.
|theyre showing the match on friday at 10 at the mamak, im going|order||Add watch the match on friday at 10 at the mamak.
|add a slot for gym somewhere on friday|order||Add gym on friday.
|yogas not on this week|order|Yoga|Delete Yoga.
|the project meeting was pushed to thursday|order|Project meeting|Move Project meeting to thursday.
|our meeting starts half an hour later on tuesday|order|Project meeting|Move Project meeting half an hour later.
|can we do the project meeting on zoom instead|order|Project meeting|Set the place of Project meeting to zoom.
|yoga runs till 8 this time|order|Yoga|Make Yoga end at 8.
|30 minutes is enough for the meeting|order|Project meeting|Make Project meeting 30 minutes long.
|i wont make it to yoga|chat|Yoga|
|call the project meeting sprint review from now on|order|Project meeting|Rename Project meeting to sprint review.
|the essay draft is due a day earlier now|order|Essay draft|Move Essay draft a day earlier.
|move my wednesday stuff to friday|order||Move everything on wednesday to friday.
|zoe wants to eat at 8 instead of 7|order|dinner with Zoe|Move dinner with Zoe to 8.
|the restaurant for friday is the thai place on mill road|order|dinner with Zoe|Set the place of dinner with Zoe to the thai place on mill road.
|yoga clashes with my shift, put it an hour earlier|order|Yoga|Move Yoga an hour earlier.
|meeting on tuesday is in the library now, not in b12|order|Project meeting|Set the place of Project meeting to the library.
|what if we met on wednesday instead|order|Project meeting|Move Project meeting to wednesday.
|my essay draft got two extra days|order|Essay draft|Move Essay draft 2 days later.
|get rid of yoga|order|Yoga|Delete Yoga.
|i dont need the meeting in there anymore|order|Project meeting|Delete Project meeting.
|yoga moved up, its at 5 now|order|Yoga|Move Yoga to 5.
|make the meeting an hour and a half|order|Project meeting|Make Project meeting an hour and a half long.
|the group cant do tuesday, theyre all free friday at 10|order|Project meeting|Move Project meeting to friday at 10.
|friday dinner is off, zoe is sick|order|dinner with Zoe|Drop the card dinner with Zoe.
|put a note on yoga to bring my own mat|order|Yoga|Add a note to Yoga: bring my own mat.
|write in the meeting that i have to bring the poster|order|Project meeting|Add a note to Project meeting: bring the poster.
|hows my week looking|ask||What is on this week?
|anything on tomorrow morning|ask||What is on tomorrow morning?
|am i free after 6 on tuesday|ask||Am I free on tuesday after 6?
|what time do i start on tuesday|ask||What comes first on tuesday?
|when am i done on wednesday|ask||What is the last thing on wednesday?
|do i have more than one thing on tuesday|ask||What is on tuesday?
|wheres the project meeting again|ask|Project meeting|Where is Project meeting?
|is my weekend free|ask||What is on this weekend?
|which day next week is the busiest|ask||Which day next week is the busiest?
|did i put the optician in|ask||Is optician in my calendar?
|when did i say the essay was due|ask|Essay draft|When is Essay draft due?
|how much time till the essay|ask|Essay draft|How many days until Essay draft?
|whats due first|ask||What is due first?
|can i still go to the cinema on wednesday night|ask||Am I free on wednesday evening?
|what have i got between 12 and 3 on tuesday|ask||What is on tuesday from 12 to 3?
|who am i having dinner with on friday|ask|dinner with Zoe|What is on friday evening?
|do i have to get up early on wednesday|ask||What comes first on wednesday?
|is thursday completely empty|ask||What is on thursday?
|when can i fit in 2 hours for the essay before friday|ask|Essay draft|When am I free before friday?
|find me a free evening next week|ask||When am I free in the evening next week?
|how long is yoga|ask|Yoga|How long is Yoga?
|does the meeting overlap with anything|ask|Project meeting|Does Project meeting clash with anything?
|do yoga and dinner clash|ask|Yoga|Does Yoga clash with anything?
|which comes first, the essay or yoga|ask|Essay draft|Which is first, Essay draft or Yoga?
|how many days between the meeting and the essay deadline|ask|Project meeting|How many days are between Project meeting and Essay draft?
|did i have anything last thursday|ask||What was on last thursday?
|whats on for the rest of today|ask||What is on today after now?
|do i need to be anywhere at 3 on tuesday|ask||Am I free on tuesday at 3?
|remind me what im doing on friday|ask||What is on friday?
|any deadlines this month|ask||What is due this month?
|is anything due before the weekend|ask||What is due before saturday?
|how long do i have between yoga and nothing, i mean when does it finish|ask|Yoga|When does Yoga end?
|i have to leave the house 40 min before yoga, when is that|ask|Yoga|Yoga is 40 minutes away. When do I have to leave?
|will i make it to the meeting if my class ends at 1.30|ask|Project meeting|When is Project meeting?
|am i forgetting anything|ask||What is still to do?
card|make it 90 minutes|order|dinner with Zoe|Make dinner with Zoe 90 minutes long.
card|her brother is coming too|order|dinner with Zoe|Rename dinner with Zoe to dinner with Zoe and her brother.
card|no wait saturday|order|dinner with Zoe|Move dinner with Zoe to saturday.
card|its at the new place by the river|order|dinner with Zoe|Set the place of dinner with Zoe to the new place by the river.
card|can we do that every friday|order|dinner with Zoe|Make dinner with Zoe every week.
card|just this once is fine|chat|dinner with Zoe|
card|do i have something else that evening|ask|dinner with Zoe|What is on on friday evening?
card|she only gets off work at 7.30|order|dinner with Zoe|Move dinner with Zoe to 7.30 pm.
card|remind me to book a table the day before|order|dinner with Zoe|Add a task: book a table, due thursday.
card|and drinks after that|order|dinner with Zoe|Add drinks on friday after dinner with Zoe.
card|change the name to zoes birthday|order|dinner with Zoe|Rename dinner with Zoe to Zoe's birthday.
card|looks good|chat||
card|hmm maybe not|order|dinner with Zoe|Drop the card dinner with Zoe.
card|which friday is that|ask|dinner with Zoe|When is dinner with Zoe?
card|will it take long|ask|dinner with Zoe|How long is dinner with Zoe?
card|i need to leave 20 minutes before that|chat|dinner with Zoe|
card|we also have to buy a present before that|order|dinner with Zoe|Add a task: buy a present, due friday.
task|sunday is fine too|order|pay the rent|Move pay the rent to sunday.
task|its 450 btw|chat|pay the rent|
task|remind me a day earlier|order|pay the rent|Move pay the rent a day earlier.
task|and the electricity|order|pay the rent|Add a task: pay the electricity, due friday.
task|did that this morning|order|pay the rent|Mark pay the rent as done.
two|the lunch is at noon not 1|order|lunch with max|Move lunch with max to noon.
two|skip the gym one|order|gym|Drop the card gym.
two|both an hour later|order|gym|Move gym an hour later. // Move lunch with max an hour later.
two|which one is first|ask|gym|Which is first, gym or lunch with max?
two|do they clash|ask|gym|Does gym clash with anything?
two|put them on wednesday|order|gym|Move gym to wednesday. // Move lunch with max to wednesday.
moved|back to how it was|order|Yoga|Undo the last change.
moved|and tell max|text|Yoga|Write a message to Max that Yoga has moved.
moved|half an hour more|order|Yoga|Move Yoga half an hour later.
moved|same for the meeting|order|Yoga|Move Project meeting the same way.
moved|does that clash with anything now|ask|Yoga|Does Yoga clash with anything?
moved|did you change the calendar|ask|Yoga|When is Yoga?
moved|thats better|chat||
moved|keep it an hour long tho|chat|Yoga|
moved|is there still time to eat before|ask|Yoga|What is on before Yoga?
later|by how much|ask|Project meeting|When is Project meeting?
later|and it ends at 4 now?|ask|Project meeting|When does Project meeting end?
later|cut it to 45 minutes|order|Project meeting|Make Project meeting 45 minutes long.
when|too early, can it be after lunch|order|Yoga|Move Yoga to the afternoon.
when|and how do i get there|outside|Yoga|How do I get to Yoga?
when|how long do i need to get there|outside|Yoga|How long is the way to Yoga?
when|i cant go this time|chat|Yoga|
when|bring my mat, write that down|order|Yoga|Add a note to Yoga: bring my mat.
when|whats after it|ask|Yoga|What comes after Yoga?
when|who else is coming|ask|Yoga|Who comes to Yoga?
next|and after that|ask|Project meeting|What comes after Project meeting?
next|how long till then|ask|Project meeting|How long is it until Project meeting?
next|do i need to bring something|ask|Project meeting|What do I need to bring to Project meeting?
next|ugh forgot about that one|chat|Project meeting|
day|and in the evening|ask||What is on tuesday evening?
day|anything before that|ask|Project meeting|What is on before Project meeting?
day|then gym at 5|order||Add gym on tuesday at 5.
day|move it to the day after|order|Project meeting|Move Project meeting to wednesday.
day|so my morning is free|ask||Am I free on tuesday morning?
free|ok put zoe in at 11|order||Add Zoe on thursday at 11.
free|good, then ill sleep in|chat||
free|lets use it for the essay, 10 to 12|order|Essay draft|Add work on the essay on thursday from 10 to 12.
freeweek|the first one is good, 2 oclock|order||Add it on the first free day at 2.
freeweek|which of them has nothing at all|ask||Which day is completely free?
freeweek|thursday then, whole morning|order||Add it on thursday morning.
wkend|great, laundry on saturday at 10 then|order||Add laundry on saturday at 10.
wkend|good, i need the rest|chat||
wkend|and the one after|ask||What is on next weekend?
askday|the day after the meeting|order|swimming|Add swimming on wednesday.
askday|whenever im free in the morning|ask|swimming|When am I free in the morning?
askday|dunno yet, just note it|order|swimming|Add a task: swimming.
askhour|as early as possible|ask||When am I free that day?
askhour|all day is fine|order||Add it all day.
half|morning, i hate swimming at night|order|swimming|Add swimming on thursday at 8 am.
half|evening pls and max is coming|order|swimming|Add swimming with Max on thursday at 8 pm.
half|actually make it friday, evening|order|swimming|Add swimming on friday at 8 pm.
noname|call with the bank|order||Add call with the bank on thursday at 5 pm.
noname|its for the thing with max|order||Add thing with Max on thursday at 5 pm.
noname|forget it|order||Drop it.
trip|every day|order|away|Add away from 10 January to 12 January, all day.
trip|just the first day|order|away|Add away on 10 January, all day.
trip|dont plan anything on those days|order|away|Add away from 10 January to 12 January, all day.
trip|how many days is that|ask|away|How many days are between 10 January and 12 January?
towhen|no idea, whats free|ask|Yoga|When am I free?
towhen|a day later|order|Yoga|Move Yoga a day later.
towhen|the week after|order|Yoga|Move Yoga to the week after.
towhen|forget it, leave it there|chat|Yoga|
tasks|the first one is done|order|Essay draft|Mark Essay draft as done.
tasks|how many days for the essay|ask|Essay draft|How many days until Essay draft?
tasks|which one is the most urgent|ask||What is due first?
tasks|give me 2 hours for it tomorrow at 4|order|Essay draft|Add work on the essay tomorrow from 4 to 6.
tasks|and exams|ask||Which exams are ahead?
ticked|no thats wrong, its not finished|order|Essay draft|Drop the card Essay draft.
ticked|whats left then|ask||What is still to do?
ticked|finally|chat|Essay draft|
share|and the lab test|ask|Lab test|How much is Lab test worth?
share|and both|ask|Essay|How much are Lab test and Essay together?
share|is that more than the final|ask|Essay|Which is worth more, Essay or Final?
share|when is it due|ask|Essay|When is Essay?
share|what if im 2 days late|ask|Essay|How much do I lose for 2 days late?
share|can i pass without it|ask|Essay|Can I still pass without the Essay?
share|i got 70 on it|ask|Essay|With 70 for Essay, how many marks is that?
week|whats it about|ask|Lab test|What does Lab test cover?
week|whats before that|ask|Lab test|What is in week 3?
week|do we have a test in that week|ask||Is there a test in week 9?
week|who teaches that|ask||Who teaches BIO110?
week|i missed that one|chat||
late|and 3 days|ask|Essay|How much do I lose for 3 days late?
late|is there a limit|ask|Essay|Until when can Essay be handed in late?
score|and if i get 60 in the essay|ask|Essay|With 60 for Essay, how many marks is that?
score|what do i need in the final then to get 75|ask|Final|What do I need in the Final to get 75 overall?
score|is that a good mark|ask|Lab test|Is 14 out of 20 in the Lab test good?
score|so how many marks do i have now|ask|Lab test|How many marks do I have so far?
need|thats impossible|chat|Final|
need|and for 60|ask|Final|What do I need in the Final to get 60 overall?
need|what if i do really well in the essay|ask|Essay|With 90 for Essay, what do I need in the Final to get 70 overall?
parts|and which one comes first|ask||Which part of the course is first?
parts|how many tests is that in all|ask||How many tests are in the plan of BIO110?
app|i dont see that button|app||Where is that button?
app|does it cost anything|app||Does the program cost anything?
app|ok found it|chat||
app|and on my phone|app||Can I use the program on my phone?
text|say its because of the bus|text||Change the text: say it is because of the bus.
text|dont mention the exam|text||Change the text: do not mention the exam.
text|less formal, hes a friend|text||Make the text less formal.
text|send it to him|outside||Send the text to him.
text|and one for the group as well|text||Write the same text for the group.
mail|add that i attached the file|text||Add to the mail that the file is attached.
mail|in malay|text||Write the mail in Malay.
know|and the other one|know||Explain the other one.
know|i still dont get it|know||Explain it again in simpler words.
know|make 3 questions about it|text||Write 3 questions about it to practise with.
know|is that in my slides|ask||Is it in my files?
sad|he didnt even say sorry|chat||
sad|what would you do|know||What should I do about it?
sad|anyway what have i got tomorrow|ask||What is on tomorrow?
clash|then move the later one|order||Move the later one.
clash|thats ok ill leave early|chat||
clash|which one is longer|ask||Which one is longer?
plan|not on sunday|order||Leave Sunday out of the study plan.
plan|looks tight|chat||
plan|add an hour for the lab test|order|Lab test|Add study for the Lab test, 1 hour.
drop|the other one stays|chat||
drop|and the task too|order|Essay draft|Delete Essay draft.
|yoga to 7 and the project meeting to 3.30|order|Yoga|Move Yoga to 7 pm. // Move Project meeting to 3.30 pm.
|push yoga to thursday and the essay to monday|order|Yoga|Move Yoga to thursday. // Move Essay draft to monday.
|yoga is off, ill do laundry from 6 to 7 instead|order|Yoga|Delete Yoga. // Add laundry on wednesday from 6 to 7 pm.
|cancel the project meeting, and yoga starts at half 6 now|order|Project meeting|Delete Project meeting. // Move Yoga to 6.30 pm.
|choir on saturday 9 to 11, and before that breakfast with dad at 8|order||Add choir on saturday from 9 to 11 am. // Add breakfast with dad on saturday at 8 am.
|essay is done. anything else due before sunday?|order|Essay draft|Mark Essay draft as done. // What is due before sunday?
|sent off the essay and also when is yoga|order|Essay draft|Mark Essay draft as done. // When is Yoga?
|buy a card for max by thursday and wrap the present by friday|order||Add a task: buy a card for max, due thursday. // Add a task: wrap the present, due friday.
|print the posters and book the room, both by wednesday|order||Add a task: print the posters, due wednesday. // Add a task: book the room, due wednesday.
|project meeting is on thursday now, does it hit anything|order|Project meeting|Move Project meeting to thursday. // Does Project meeting clash with anything?
|brunch sunday at 11 and i have to bring the cake|order||Add brunch on sunday at 11 am. // Add a task: bring the cake, due sunday.
|violin monday 4 to 5, then tutoring till 7|order||Add violin on monday from 4 to 5 pm. // Add tutoring on monday from 5 to 7 pm.
|yoga goes to 8 and call it hot yoga|order|Yoga|Move Yoga to 8 pm. // Rename Yoga to hot yoga.
|yoga is in the big hall now and starts 15 minutes later|order|Yoga|Set the place of Yoga to the big hall. // Move Yoga 15 minutes later.
|whats on tuesday and whats on wednesday|ask||What is on tuesday? // What is on wednesday?
|who teaches bio and how much is the final|ask||Who teaches BIO110? // How much is Final worth?
|doctor at 9 on friday. oh and the essay is done|order||Add doctor on friday at 9 am. // Mark Essay draft as done.
|swimming tue and thu at 7am|order||Add swimming on tuesday at 7 am. // Add swimming on thursday at 7 am.
|no yoga this week, and the project meeting takes two hours|order|Yoga|Delete Yoga. // Make Project meeting 2 hours long.
|put yoga at 5 and then drinks with zoe at 7|order|Yoga|Move Yoga to 5 pm. // Add drinks with Zoe on wednesday at 7 pm.
|two deadlines: lab form tuesday, photo consent the 14th|order||Add a task: lab form, due tuesday. // Add a task: photo consent, due the 14th.
|my cousin gets here saturday at 2, and we go to the zoo on sunday|order||Add cousin arrives on saturday at 2 pm. // Add zoo on sunday.
two|gym at 8 and lunch at 12.30|order|gym|Move gym to 8 pm. // Move lunch with max to 12.30 pm.
two|both off|order|gym|Drop the card gym. // Drop the card lunch with max.
two|the second one is wrong, its at 2|order|lunch with max|Move lunch with max to 2 pm.
two|drop the first|order|gym|Drop the card gym.
|yoga: 6.30, not 6|order|Yoga|Move Yoga to 6.30 pm.
|project meeting thursday not tuesday|order|Project meeting|Move Project meeting to thursday.
|wednesdays no good for yoga, friday then|order|Yoga|Move Yoga to friday.
|its 3 for the project meeting btw|order|Project meeting|Move Project meeting to 3 pm.
|essay deadline -> sunday|order|Essay draft|Move Essay draft to sunday.
|i got the day of yoga wrong, its thursday|order|Yoga|Move Yoga to thursday.
|the essay got an extension till the 12th|order|Essay draft|Move Essay draft to the 12th.
|yoga is 2 days later this time|order|Yoga|Move Yoga 2 days later.
|the project meeting runs until 4|order|Project meeting|Make Project meeting end at 4.
|project meeting same day but 10am|order|Project meeting|Move Project meeting to 10 am.
|yoga now in studio 2|order|Yoga|Set the place of Yoga to studio 2.
|yoga: only 45 min|order|Yoga|Make Yoga 45 minutes long.
|we agreed on thursday noon for the project meeting|order|Project meeting|Move Project meeting to thursday at noon.
|tuesdays full for me, project meeting has to be thursday|order|Project meeting|Move Project meeting to thursday.
|yoga would be better on sunday|order|Yoga|Move Yoga to sunday.
|they changed yoga to 7.15|order|Yoga|Move Yoga to 7.15 pm.
moved|and the meeting the same|order|Project meeting|Move Project meeting to thursday.
moved|no the 8th|order|Yoga|Move Yoga to the 8th.
later|make that half past 3|order|Project meeting|Move Project meeting to 3.30 pm.
|ugh what a morning. ok so choir on saturday at 9|order||Add choir on saturday at 9 am.
|mum says hi btw, dinner with her on sunday 6pm|order||Add dinner with mum on sunday at 6 pm.
|sorry im on the bus lol, is yoga still on wednesday|ask|Yoga|When is Yoga?
|long story but i can only make yoga at 8|order|Yoga|Move Yoga to 8 pm.
|chior practise sat 9am|order||Add choir practice on saturday at 9 am.
|mvoe yoga to thrusday pls|order|Yoga|Move Yoga to thursday.
|the esay is dnoe|order|Essay draft|Mark Essay draft as done.
|wats on wendesday|ask||What is on wednesday?
|is the essay done|ask|Essay draft|Is Essay draft done?
|did i already hand in the essay|ask|Essay draft|Is Essay draft done?
|anything after 6 on wednesday|ask||What is on wednesday after 6 pm?
|have i got something before noon tomorrow|ask||What is on tomorrow before noon?
|which one is longer, yoga or the project meeting|ask||Which is longer, Yoga or Project meeting?
|is there time for a coffee between the project meeting and 5|ask|Project meeting|Am I free on tuesday from 3 to 5 pm?
|is yoga before or after the project meeting|ask||Which comes first, Yoga or Project meeting?
|when did we say for the project meeting|ask|Project meeting|When is Project meeting?
|do i still have yoga this week|ask|Yoga|Is Yoga in my calendar?
|how many things are on this week|ask||What is on this week?
""";

    internal const string Zh = """
@card S: 周五晚上七点和小周吃饭 A: 已放进待确认：1月8日 周五 19:00-20:00 和小周吃饭。
@moved S: 把瑜伽挪到周四 A: 「瑜伽」已改到 1月7日 周四 18:00-19:00（原来是 1月6日 周三）。
@later S: 项目会往后推一小时 A: 「项目会」已改到 1月5日 周二 15:00-16:00（原来是 14:00-15:00）。
@when S: 瑜伽是哪天 A: 是这一条：1月6日 周三 18:00-19:00 瑜伽。
@day S: 周二有什么事 A: 1月5日 周二，日历里有 1 条： - 14:00-15:00 项目会
@free S: 周四有空吗 A: 1月7日 周四，日历里没有安排，有空。
@freeweek S: 下周哪天有空 A: 1月4日 周一到1月10日 周日，日历里有 3 条。没有安排的日子：1月4日 周一、1月7日 周四、1月9日 周六、1月10日 周日
@askday S: 加个游泳 A: 「游泳」是哪一天？
@askhour S: 周四游泳 A: 「游泳」，1月7日 周四。几点？没定可以先记成全天。
@towhen S: 瑜伽能不能挪一下 A: 「瑜伽」现在是 1月6日 周三 18:00-19:00。要改到什么时候？
@tasks S: 还有什么没做 A: 还没做完的任务有 1 个： - 1月8日 周五 截止 论文初稿
@share S: 实验考占多少 A: 10%。资料里写的是「实验考 10%」。
@week S: 第9周讲什么 A: 第 9 周，资料里写的是「第9周 基因，论文截止」。
@late S: 论文迟交会怎样 A: 每天扣 5%。资料里写的是「迟交：每天扣 5%」。
@parts S: BIO110 分几部分 A: 3 部分：实验考（10%）、论文（30%）、期末（60%）。
@app S: 提醒是怎么弄的 A: 使用说明《提醒》里写着：日程开始前 15 分钟出一张卡片。
@text S: 跟小周说一声我周五来不了 A: 小周，我周五来不了。
@mail S: 给高老师写封信说我病了 A: 高老师，您好。我病了，周二不能来上课。
@know S: 细胞是什么 A: 细胞是身体里最小的有生命的部分。
@sad S: 驾照没考过 A: 哎呀，真可惜。
@drop S: 取消瑜伽 A: 日历里有 1 条和「瑜伽」对得上： - 瑜伽 1月6日 周三 18:00-19:00。删除要在日历页上点，我没有删任何东西。
@plan S: 给期末排个学习计划 A: 排了 1月4日到1月17日：期末；5 个时间段，共 7.5 小时。
@clash S: 瑜伽放周二两点行吗 A: 要是这样改，「瑜伽」就是 1月5日 周二 14:00-15:00。那个时间有项目会。日历现在没有改。
card|把阿杰也叫上|order|和小周吃饭|把和小周吃饭的名字改成和小周、阿杰吃饭。
card|带上她妹妹|order|和小周吃饭|把和小周吃饭的名字改成和小周、她妹妹吃饭。
card|阿杰也来|order|和小周吃饭|把和小周吃饭的名字改成和小周、阿杰吃饭。
card|其实是她生日|order|和小周吃饭|把和小周吃饭的名字改成小周生日饭。
card|她八点才下班|order|和小周吃饭|把和小周吃饭改到八点。
card|还是八点吧|order|和小周吃饭|把和小周吃饭改到八点。
card|七点半|order|和小周吃饭|把和小周吃饭改到七点半。
card|估计要吃到十点|order|和小周吃饭|把和小周吃饭改成吃到十点。
card|得三个小时|order|和小周吃饭|把和小周吃饭改成三个小时。
card|你给我留了多久|ask|和小周吃饭|和小周吃饭要多久？
card|几点能结束|ask|和小周吃饭|和小周吃饭几点结束？
card|还有多久开始|ask|和小周吃饭|离和小周吃饭还有多久？
card|那天是几号来着|ask|和小周吃饭|和小周吃饭是什么时候？
card|那天晚上还有别的吗|ask|1月8日 周五晚上|周五晚上有什么安排？
card|会不会撞上什么|ask|和小周吃饭|和小周吃饭跟别的有冲突吗？
card|路上要半个小时，我几点走|ask|和小周吃饭|去和小周吃饭路上要半个小时，几点出门？
card|吃完去看九点的电影|order|和小周吃饭|加看电影，周五晚上九点。
card|吃之前先去取蛋糕|order|和小周吃饭|加取蛋糕，周五。
card|地址写上，中山路十二号|order|和小周吃饭|和小周吃饭的地点写中山路十二号。
card|在她家吃|order|和小周吃饭|和小周吃饭的地点写她家。
card|算了不要了|order|和小周吃饭|不要和小周吃饭这张卡片了。
card|她又放我鸽子了|order|和小周吃饭|不要和小周吃饭这张卡片了。
card|对的没错|chat||
card|她老是迟到|chat|和小周吃饭|
card|提前一个小时提醒我|order|和小周吃饭|提前一个小时提醒我。
card|下下周再来一次|order|和小周吃饭|加和小周吃饭，1月22日 周五晚上七点。
card|跟她讲一声|text|和小周吃饭|给小周写条消息：周五晚上七点吃饭。
moved|还是放回原来那天|order|瑜伽|撤销刚才的改动。
moved|想想还是周三好|order|瑜伽|撤销刚才的改动。
moved|别挪了，保持原样|order|瑜伽|撤销刚才的改动。
moved|改好了吗|ask|瑜伽|瑜伽是什么时候？
moved|那现在是几点|ask|瑜伽|瑜伽是什么时候？
moved|时间还是六点对吧|ask|瑜伽|瑜伽是什么时候？
moved|那会儿有没有别的事|ask|瑜伽|瑜伽跟别的有冲突吗？
moved|项目会也一样|order|项目会|把项目会改到周四。
moved|再晚一个小时|order|瑜伽|把瑜伽推迟一个小时。
moved|那周三就空了|ask|1月6日 周三|周三有什么安排？
moved|通知一下大家|text|瑜伽|给大家写条消息：瑜伽改到周四晚上六点了。
later|说错了，半个小时就行|order|项目会|把项目会提前半个小时。
later|跟瑜伽撞不撞|ask|项目会|项目会跟别的有冲突吗？
later|那我四点能走了|ask|项目会|项目会几点结束？
when|太晚了，早上好一点|order|瑜伽|把瑜伽改到早上。
when|能早一个小时吗|order|瑜伽|把瑜伽提前一个小时。
when|还有多久|ask|瑜伽|离瑜伽还有多久？
when|走过去十五分钟，我几点动身|ask|瑜伽|去瑜伽路上要十五分钟，几点出门？
when|完了以后有事吗|ask|瑜伽|周三 19:00 以后有空吗？
when|旁边写上二号教室|order|瑜伽|瑜伽的地点写二号教室。
when|写上带垫子|order|瑜伽|瑜伽备注带垫子。
when|那天我去不了|chat|瑜伽|
when|这次不去了|order|瑜伽|删掉瑜伽。
day|把那个挪到晚上|order|项目会|把项目会改到晚上。
day|后一天呢|ask|1月5日 周二|周三有什么安排？
day|开会之前呢|ask|1月5日 周二项目会以前|周二下午两点以前有空吗？
day|中午加个吃饭|order|1月5日 周二|加吃饭，周二中午。
day|我那天上班到五点，会放到下班以后|order|项目会|把项目会改到五点。
day|那十一点跟阿杰喝咖啡|order|1月5日 周二|加和阿杰喝咖啡，周二上午十一点。
day|晚上八点洗衣服|order|1月5日 周二|加洗衣服，周二晚上八点。
day|就这些？|ask|1月5日 周二|周二有什么安排？
free|那七点健身|order|1月7日 周四|加健身，周四晚上七点。
free|那下午两点到四点写论文初稿|order|1月7日 周四|加写论文初稿，周四下午两点到四点。
free|那周五呢|ask|1月8日 周五|周五有什么安排？
free|晚上呢|ask|1月7日 周四晚上|周四晚上有什么安排？
freeweek|那就周四，上午给我留两个小时写论文|order|1月7日 周四|加写论文初稿，周四上午，两个小时。
freeweek|周六吧，十点爬山|order|1月9日 周六|加爬山，周六上午十点。
freeweek|哪几天是周末|ask|没有安排的日子|没有安排的日子里哪几天是周末？
askday|9号|order|游泳|加游泳，9号。
askday|哪天有空就哪天|ask|游泳|这周哪天有空？
askday|还没定，先算了|order|游泳|不要游泳这张卡片了。
askhour|下了课，五点左右吧|order|游泳|加游泳，周四下午五点。
askhour|跟瑜伽一个点|order|游泳|加游泳，周四 18:00。
askhour|还不知道|order|游泳|加游泳，周四全天。
askhour|吃完午饭就去|order|游泳|加游泳，周四下午一点。
towhen|周五哪个时候有空就哪个时候|ask|瑜伽|周五什么时候有空？
towhen|第二天同一个点|order|瑜伽|把瑜伽改到周四。
towhen|算了不改|chat|瑜伽|
tasks|论文那个弄完了|order|论文初稿|论文初稿做完了。
tasks|刚交上去|order|论文初稿|论文初稿做完了。
tasks|多给我两天行不|order|论文初稿|把论文初稿推迟两天。
tasks|老师说可以拖到周一|order|论文初稿|把论文初稿改到周一。
tasks|我周日上午九点到十二点弄它|order|论文初稿|加写论文初稿，周日上午九点到十二点。
tasks|放在周六上午十点到一点|order|论文初稿|加写论文初稿，周六上午十点到一点。
tasks|大概要三个小时，排在明天晚上|order|论文初稿|加写论文初稿，明天晚上，三个小时。
tasks|还剩几天|ask|论文初稿|离论文初稿还有几天？
tasks|先弄哪个|ask||还有什么没做？
|我还差什么没弄|ask||还有什么没做？
|还有哪些没干完|ask||还有什么没做？
|有没有什么可以划掉的|ask||还有什么没做？
|今天晚上该干点啥|ask||还有什么没做？
|一堆事，我从哪开始|ask||还有什么没做？
|这周该做的都做了没|ask||还有什么没做？
|论文初稿总算交了|order|论文初稿|论文初稿做完了。
|论文初稿延到11号了|order|论文初稿|把论文初稿改到11号。
|论文初稿想早点写完|chat|论文初稿|
|周四中午前要把表交了|order||加个任务：交表，周四中午截止。
|论文初稿我周六下午写，两点到五点|order|论文初稿|加写论文初稿，周六下午两点到五点。
|我周三五点到九点上班，跟什么撞吗|ask||周三下午五点到晚上九点有空吗？
|要是周二两点来个讲座我去得了吗|ask||周二下午两点有空吗？
|阿杰问周二下午两点行不行|ask||周二下午两点有空吗？
|瑜伽馆问周四五点可不可以|ask|瑜伽|瑜伽改到周四下午五点会冲突吗？
|周三五点下班，之后还有事吗|ask||周三下午五点以后有什么安排？
|周二一点下课，然后呢|ask||周二下午一点以后有什么安排？
|周二挤得出时间喝咖啡吗|ask||周二有空吗？
|下周得去趟银行，他们周一周三上班|order||加去银行，下周。
|10号到12号我不在|order||加不在，10号到12号全天。
|周六别给我安排事|order||加空出来，周六全天。
|眯一会儿，六点喊我|order||加起床，今天六点。
|二十分钟后跟房东打电话|order||加跟房东打电话，二十分钟后。
|周日十一点左右先约着阿杰|order||加约阿杰，周日上午十一点。
|我哪天晚上有空|ask||这周哪天晚上有空？
|老记不住周二几点开会|ask|项目会|项目会是什么时候？
|周二我得去哪儿|ask||周二有什么安排？
|我记错了，瑜伽是五点不是六点|order|瑜伽|把瑜伽改到下午五点。
|瑜伽跟项目会对调一下|order|瑜伽|把瑜伽改到周二 14:00。 // 把项目会改到周三 18:00。
|周二的事全往后推一个小时|order||把周二的都推迟一个小时。
|开会的教室换成 B12 了|order|项目会|项目会的地点写 B12。
|瑜伽老师让提前十分钟到|chat|瑜伽|
|周二的会改线上了|order|项目会|项目会的地点写线上。
|论文不交还能及格吗|ask|论文|没有论文还能及格吗？
|实验考缺考会怎样|ask|实验考|BIO110 的计划里有没有写实验考缺考怎么办？
|后面还有几次考试|ask||BIO110 有几次考试？
|实验考十分拿了六分，算好吗|ask|实验考|实验考满分 10 拿了 6 分，折合多少？
|基因什么时候上|ask||基因是第几周？
|我第四周病了，落下什么了|ask|第4周|第4周讲什么？
|期末开卷吗|ask|期末|BIO110 的计划里有没有写期末是不是开卷？
|改分的事找谁|ask||BIO110 是哪位老师教？
share|都考些什么|ask|实验考|实验考考什么？
share|哪周考|ask|实验考|实验考是第几周？
share|剩下的要考多少才能到80|ask|实验考|期末要考多少分总评才能到 80？
share|比论文多吗|ask|实验考|实验考和论文哪个占得多？
week|再下一周呢|ask|第9周|第10周讲什么？
week|那是在期末前面吧|ask|第9周|论文和期末哪个先？
late|那三天呢|ask|论文|迟交 3 天扣多少？
late|周末也算吗|ask|迟交|BIO110 的计划里有没有写迟交算不算周末？
parts|哪个最重要|ask||实验考、论文和期末哪个占得多？
parts|分别在什么时候|ask||实验考、论文和期末分别是第几周？
|这玩意儿看得到我微信吗|app||这个程序看得到我的微信吗？
|你一直在听我说话吗|app||这个程序一直在听我说话吗？
|卡片一下就没了，没看清|app||这个程序的提醒卡片会停多久？
|手滑把任务点成做完了|app||在这个程序里，怎么把标成做完的任务弄回来？
|不小心点了忽略|app||在这个程序里，怎么找回忽略掉的卡片？
|怎么全是英文，换一下|app||怎么换这个程序的语言？
|今天好卡|app||这个程序为什么慢？
|黑乎乎的不好看|app||怎么换这个程序的颜色？
app|能不能早一点提醒|app|提醒|这个程序里怎么让提醒早一点？
app|太吵了|app|提醒|这个程序里怎么关掉提醒的声音？
text|别提周五|text|给小周的消息|改一下给小周的消息：不要提周五。
text|加一句不好意思|text|给小周的消息|改一下给小周的消息：加一句不好意思。
text|亲切一点|text|给小周的消息|改一下给小周的消息：语气亲切一点。
text|太生硬了|text|给小周的消息|改一下给小周的消息：语气软一点。
text|太长了|text|给小周的消息|改一下给小周的消息：短一点。
text|再说一下票钱我出|text|给小周的消息|改一下给小周的消息：说票钱我出。
text|发出去吧|outside|给小周的消息|把消息发给小周。
mail|说我有医生证明|text|给高老师的信|改一下给高老师的信：说我有医生证明。
mail|别那么正式|text|给高老师的信|改一下给高老师的信：不要那么正式。
|帮我想想怎么拒绝小周的邀请|text||给小周写条消息：我来不了，谢谢邀请。
|怎么跟阿杰开口说我不去了|text||给阿杰写条消息：我不去了。
know|有什么用|know|细胞|细胞有什么用？
know|说简单点|know|细胞|用简单的话解释什么是细胞。
know|打个比方|know|细胞|用一个比方解释什么是细胞。
sad|考官一凶我就懵了|chat||
sad|那你教教我怎么倒车|know||教我怎么倒车入库。
sad|不管了，明天有什么事|ask||明天有什么安排？
sad|还要不要再考|know|驾照|驾照还要不要再考一次？
drop|对，确定|order|瑜伽|删掉瑜伽。
drop|删吧|order|瑜伽|删掉瑜伽。
drop|那算了|chat|瑜伽|
plan|只要上午的|order|学习计划|给期末排个学习计划，只要上午。
plan|太多了吧|chat|学习计划|
plan|第一个是什么时候|ask|学习计划|学习计划的第一个时间段是什么时候？
clash|没事就这么改|order|瑜伽|把瑜伽改到周二下午两点。
clash|那四点|order|瑜伽|把瑜伽改到周二下午四点。
@task S: 周五之前提醒我交房租 A: 已放进待确认：新任务「交房租」（短期），1月8日 周五 截止。确认后才会加进任务。
@two S: 明天晚上七点健身，中午一点和阿杰吃饭 A: 已放进待确认：1月5日 周二 19:00-20:00 健身。 / 已放进待确认：1月5日 周二 13:00-14:00 和阿杰吃饭。
@next S: 接下来是什么 A: 最近的是：1月5日 周二 14:00-15:00 项目会。
@score S: 我实验考拿了14分，满分20 A: 14 分（满分 20）在实验考的 10 分里是 7 分。这是按计划算出来的。
@need S: 期末要考多少才能总评70 A: 总评 70 要看别的部分： - 别的平均 80：期末要 63 分（满分 100）。这是按计划算出来的。
@half S: 周四八点游泳 A: 「八点」是上午还是下午？
@noname S: 周四下午五点 A: 这件事叫什么？
@trip S: 10号到12号我不在 A: 「不在」从 1月10日 到 1月12日，一共 3 天。每天都加一条，还是只加其中一天？
@ticked S: 论文初稿写完了 A: 已放进待确认：完成任务：论文初稿。确认后才算做完。
@wkend S: 这周末有什么 A: 1月9日 周六、1月10日 周日，日历里没有安排。
|后天下午两点到四点在体育馆打羽毛球|order||加打羽毛球，后天下午两点到四点，地点体育馆。
|明早九点看牙，别忘了|order||加看牙，明天早上九点。
|周末要去看外婆，周六吧|order||加看外婆，周六，全天。
|约好了周四晚上八点跟阿杰视频|order||加跟阿杰视频，周四晚上八点。
|礼拜五那天下午一点半面试|order||加面试，周五下午一点半。
|13号体检|order||加体检，13号，全天。
|月底交奖学金申请，31号|order||加个任务：交奖学金申请，31号截止。
|周日前要把读书报告弄出来|order||加个任务：写读书报告，周日截止。
|下周三前选课|order||加个任务：选课，下周三截止。
|记一下，学费15号前要缴|order||加个任务：缴学费，15号截止。
|我得买电池，明天之前|order||加个任务：买电池，明天截止。
|每个周二晚上有吉他课，七点|order||加吉他课，周二晚上七点。
|晚饭跟小周，周四六点半，老地方|order||加跟小周吃晚饭，周四晚上六点半，地点老地方。
|社团招新，周六早上十点，操场|order||加社团招新，周六早上十点，地点操场。
|导师说周四上午十点找他|order||加找导师，周四上午十点。
|房东周三要来修水管，大概三点|order||加房东修水管，周三下午三点。
|周五请了半天假去办护照，早上九点|order||加办护照，周五早上九点。
|周一三五早上六点半晨跑|order||加晨跑，周一早上六点半。 // 加晨跑，周三早上六点半。 // 加晨跑，周五早上六点半。
|周四先开会十点，完了十二点跟阿杰吃饭|order||加开会，周四上午十点。 // 加跟阿杰吃饭，周四中午十二点。
|有个讲座挺想听的，周四四点，图书馆|order||加讲座，周四下午四点，地点图书馆。
|别让我忘了周五带身份证|order||加个任务：带身份证，周五截止。
|小周生日是17号|order||加小周生日，17号，全天。
|下午想剪个头，四点左右|order||加剪头，今天下午四点。
|周六下午给我留两个小时改论文|order|论文初稿|加改论文，周六下午，两个小时。
|周二早上我得早点起，六点叫我|order||加起床，周二早上六点。
|车票买好了，10号早上七点二十的高铁|order||加高铁，10号早上七点二十。
|组长让我周四把数据发他|order||加个任务：把数据发给组长，周四截止。
|下下周一开学|order||加开学，下下周一，全天。
|晚上八点到十点看球|order||加看球，今天晚上八点到十点。
|跟高老师约了答疑，周三两点，他办公室|order||加高老师答疑，周三下午两点，地点高老师办公室。
|周四有考试吗？没有的话加个复习，晚上七点|order||加复习，周四晚上七点。
|明天去超市，顺便买牛奶|order||加去超市买牛奶，明天。
|周六上午十点爬山，跟阿杰还有小周|order||加跟阿杰、小周爬山，周六上午十点。
|瑜伽晚半小时|order|瑜伽|把瑜伽推迟半小时。
|瑜伽老师病了，这周不上了|order|瑜伽|删掉瑜伽。
|瑜伽换成周四同一时间|order|瑜伽|把瑜伽改到周四。
|项目会三点才开始|order|项目会|把项目会改到下午三点。
|项目会改线上了|order|项目会|把项目会的地点改成线上。
|项目会只开半个小时|order|项目会|把项目会改成半个小时。
|项目会要开到四点半|order|项目会|把项目会改到 14:00 到 16:30。
|项目会提前到一点吧|order|项目会|把项目会改到下午一点。
|明天的会推到后天|order|项目会|把项目会改到后天。
|周三六点那个取消了|order|瑜伽|删掉瑜伽。
|和小周吃饭改成吃火锅|order|和小周吃饭|把和小周吃饭的名字改成和小周吃火锅。
|小周说周五不行，周六吧|order|和小周吃饭|把和小周吃饭改到周六。
|论文老师多给了三天|order|论文初稿|把论文初稿推迟三天。
|论文我昨晚就交了|order|论文初稿|论文初稿做完了。
|论文截止提前了，周四就要|order|论文初稿|把论文初稿改到周四。
|瑜伽在哪上来着，写上三楼|order|瑜伽|把瑜伽的地点改成三楼。
|周二那个会帮我标一下要带U盘|order|项目会|项目会的备注写：带U盘。
|项目会叫上阿杰|order|项目会|把项目会的名字改成项目会（和阿杰）。
|我瑜伽那天有事，挪到周五晚上六点|order|瑜伽|把瑜伽改到周五晚上六点。
|刚才说错了，不是瑜伽，是项目会要改到周四|order|项目会|把项目会改到周四。
|明天忙不忙|ask||明天有什么安排？
|周三有空跟人喝咖啡吗，下午|ask||周三下午有空吗？
|这周还有几个会|ask||这周有什么安排？
|周二开完会几点|ask|项目会|项目会几点结束？
|瑜伽跟吃饭是同一天吗|ask|瑜伽|瑜伽是什么时候？ // 和小周吃饭是什么时候？
|我这周末是不是没事|ask||周末有什么安排？
|论文还有几天|ask|论文初稿|离论文初稿还有几天？
|离考试还有多久|ask||离考试还有几天？
|周五之前我要干嘛|ask||周五之前要交什么？
|下一次瑜伽呢|ask|瑜伽|瑜伽是什么时候？
|我是不是答应了谁周五吃饭|ask|和小周吃饭|周五有什么安排？
|今天就没事了吧|ask||今天有什么安排？
|哪天最闲|ask||这周哪天最空？
|周四早上能睡懒觉吗|ask||周四早上有空吗？
|开会那天还有别的吗|ask|项目会|周二有什么安排？
|会不会跟瑜伽撞，周三六点半的话|ask|瑜伽|周三晚上六点半有空吗？
|我几点得出门去开会，路上要二十分钟|ask|项目会|项目会路上要二十分钟，几点得出门？
|有什么快到期了|ask||最近要交的是什么？
|11号那周我有什么|ask||11号那一周有什么安排？
|周六能不能约人|ask||周六有空吗？
|和小周那顿饭确定了吗|ask|和小周吃饭|和小周吃饭在我的日历里吗？
|我记得有个会，周几来着|ask|项目会|项目会是什么时候？
|BIO110 期末占一半以上吧|ask|期末|期末占多少？
|实验考考哪几章|ask|实验考|实验考考什么？
|论文几周交|ask|论文|论文是第几周？
|没有第9周的课吗|ask||第9周讲什么？
|论文拖到周一还收吗|ask|论文|论文迟交三天会扣多少？
|实验考和论文一共占多少|ask||实验考和论文一共占多少？
|这门课谁带|ask||BIO110 是谁教的？
|基因是哪周讲的|ask||基因是第几周？
|期末考什么范围|ask|期末|期末考什么？
|我资料里有没有讲细胞的|ask||我的资料里有讲细胞的吗？
|卡片一会儿就没了，能留久点吗|app||提醒卡片能停留久一点吗？
|怎么把课件放进去|app||怎么导入资料？
|这个能装手机上吗|app||手机上能用吗？
|换成深色|app||怎么换成深色？
|你会不会把我的东西传到网上|app||我的数据会传到网上吗？
|误删了怎么找回来|app||删掉的东西怎么找回来？
|帮我跟房东说一声，水管漏了|text||写条消息给房东：水管漏了。
|替我回阿杰，说好的没问题|text||写条消息给阿杰：好的，没问题。
|给高老师发个邮件，请周二的假，发烧|text||写封邮件给高老师：周二请假，因为发烧。
|帮我想个发言的开头|text||写一个发言的开头。
|把这句话改得正式点：老师我作业忘带了|text||把这句话改得正式一点：老师我作业忘带了。
|翻成英文：我会晚到十分钟|text||把这句话翻成英文：我会晚到十分钟。
|出三道关于细胞的题|text||出三道关于细胞的练习题。
|光合作用是咋回事|know||光合作用是怎么回事？
|怎么记单词快一点|know||怎么记单词快一点？
|一英里是多少公里|know||一英里是多少公里？
|明天下雨吗|outside||明天会下雨吗？
|帮我打印一下论文|outside||打印论文。
|食堂几点关门|outside||食堂几点关门？
|帮我抢张票|outside||买票。
|累死了|chat||
|哈哈你真逗|chat||
|早啊|chat||
|没事了谢谢|chat||
|烦死了，又下雨|chat||
|我好像感冒了|chat||
|今天考得还行|chat||
card|多留点时间，一个半小时|order|和小周吃饭|把和小周吃饭改成一个半小时。
card|她哥哥也来|order|和小周吃饭|把和小周吃饭的名字改成和小周、她哥哥吃饭。
card|不对，周六|order|和小周吃饭|把和小周吃饭改到周六。
card|在河边新开那家|order|和小周吃饭|把和小周吃饭的地点改成河边新开那家。
card|以后每周五都这样|order|和小周吃饭|和小周吃饭每周都加。
card|就这一次|chat|和小周吃饭|
card|那天晚上还有别的事吗|ask|和小周吃饭|周五晚上有什么安排？
card|她七点半才下班|order|和小周吃饭|把和小周吃饭改到晚上七点半。
card|提前一天提醒我订位|order|和小周吃饭|加个任务：订位，周四截止。
card|吃完去看电影|order|和小周吃饭|加看电影，周五晚上，在和小周吃饭之后。
card|改叫小周生日饭|order|和小周吃饭|把和小周吃饭的名字改成小周生日饭。
card|可以可以|chat||
card|还是算了吧|order|和小周吃饭|不要和小周吃饭这张卡片。
card|是哪个周五|ask|和小周吃饭|和小周吃饭是什么时候？
card|大概要多久|ask|和小周吃饭|和小周吃饭要多久？
card|还得先买个礼物|order|和小周吃饭|加个任务：买礼物，周五截止。
card|写上带礼物|order|和小周吃饭|和小周吃饭的备注写：带礼物。
card|我说的是中午|order|和小周吃饭|把和小周吃饭改到中午十二点。
card|到时候我请客哈哈|chat||
task|周日也行|order|交房租|把交房租改到周日。
task|对了是450|chat|交房租|
task|早一天提醒我|order|交房租|把交房租提前一天。
task|还有电费|order|交房租|加个任务：交电费，周五截止。
task|早上已经交了|order|交房租|交房租做完了。
two|吃饭是十二点不是一点|order|和阿杰吃饭|把和阿杰吃饭改到中午十二点。
two|健身那个不要了|order|健身|不要健身这张卡片。
two|都晚一个小时|order|健身|把健身推迟一个小时。 // 把和阿杰吃饭推迟一个小时。
two|哪个在前|ask|健身|健身和和阿杰吃饭哪个在前？
two|撞不撞|ask|健身|健身会冲突吗？
two|都挪到周三|order|健身|把健身改到周三。 // 把和阿杰吃饭改到周三。
moved|还是改回去吧|order|瑜伽|撤销刚才的改动。
moved|跟阿杰说一声|text|瑜伽|写条消息给阿杰：瑜伽改时间了。
moved|再晚半小时|order|瑜伽|把瑜伽推迟半小时。
moved|现在有没有撞到什么|ask|瑜伽|瑜伽会冲突吗？
moved|你改了没|ask|瑜伽|瑜伽是什么时候？
moved|这样好多了|chat||
moved|时间还是一个小时哈|chat|瑜伽|
moved|开始前来得及吃饭吗|ask|瑜伽|瑜伽前面是什么？
later|推了多少|ask|项目会|项目会是什么时候？
later|那现在四点结束对吧|ask|项目会|项目会几点结束？
later|缩短到45分钟|order|项目会|把项目会改成45分钟。
when|太早了，放下午行不|order|瑜伽|把瑜伽改到下午。
when|怎么过去|outside|瑜伽|怎么去瑜伽那里？
when|这次我去不了|chat|瑜伽|
when|带垫子，记一下|order|瑜伽|瑜伽的备注写：带垫子。
when|后面还有什么|ask|瑜伽|瑜伽后面是什么？
when|还有谁去|ask|瑜伽|瑜伽有谁参加？
when|那天别的都推掉|order|瑜伽|删掉周三别的安排。
next|再后面呢|ask|项目会|项目会后面是什么？
next|还有多久开始|ask|项目会|项目会还有多久开始？
next|要带东西吗|ask|项目会|项目会要带什么？
next|哎呀差点忘了|chat|项目会|
day|晚上呢|ask||周二晚上有什么安排？
day|在那之前呢|ask|项目会|项目会前面是什么？
day|那五点去健身|order||加健身，周二下午五点。
day|挪到第二天|order|项目会|把项目会改到周三。
day|那我早上没事咯|ask||周二早上有空吗？
day|那天我请假了|chat||
free|那把小周约在十一点|order||加约小周，周四上午十一点。
free|好，那我睡个懒觉|chat||
free|用来写论文吧，十点到十二点|order|论文初稿|加写论文，周四上午十点到十二点。
free|晚上也空吗|ask||周四晚上有空吗？
freeweek|第一个就行，两点|order||加在第一个空的日子下午两点。
freeweek|哪天一件事都没有|ask||哪天完全没有安排？
freeweek|那周四，整个上午|order||加在周四上午。
wkend|太好了，那周六十点洗衣服|order||加洗衣服，周六上午十点。
wkend|好，我要歇一歇|chat||
wkend|下个周末呢|ask||下周末有什么安排？
askday|开会后一天|order|游泳|加游泳，周三。
askday|我哪天早上有空|ask|游泳|哪天早上有空？
askday|还没定，先记着|order|游泳|加个任务：游泳。
askday|这周末吧，周日|order|游泳|加游泳，周日。
askhour|瑜伽一样的时间|order|游泳|加游泳，周四晚上六点。
askhour|越早越好|ask|游泳|周四什么时候有空？
askhour|全天就行|order|游泳|加游泳，周四，全天。
askhour|吃完晚饭吧，七点半|order|游泳|加游泳，周四晚上七点半。
half|早上，我不喜欢晚上游|order|游泳|加游泳，周四早上八点。
half|晚上，阿杰也来|order|游泳|加和阿杰游泳，周四晚上八点。
half|改周五吧，晚上|order|游泳|加游泳，周五晚上八点。
noname|跟银行打电话|order||加跟银行打电话，周四下午五点。
noname|跟阿杰那个事|order||加跟阿杰的事，周四下午五点。
noname|算了|order||不要了。
trip|每天都要|order|不在|加不在，10号到12号，全天。
trip|就第一天|order|不在|加不在，10号，全天。
trip|那几天别排事|order|不在|加不在，10号到12号，全天。
trip|一共几天啊|ask|不在|10号到12号一共几天？
towhen|不知道，哪天空|ask|瑜伽|哪天有空？
towhen|晚一天|order|瑜伽|把瑜伽推迟一天。
towhen|下个礼拜吧|order|瑜伽|把瑜伽改到下周。
towhen|算了，别动了|chat|瑜伽|
tasks|第一个弄完了|order|论文初稿|论文初稿做完了。
tasks|论文还剩几天|ask|论文初稿|离论文初稿还有几天？
tasks|哪个最急|ask||哪个最先到期？
tasks|明天四点给它留两个小时|order|论文初稿|加写论文，明天下午四点到六点。
tasks|考试呢|ask||最近有什么考试？
ticked|不对不对，还没写完|order|论文初稿|不要论文初稿这张卡片。
ticked|那还剩什么|ask||还有什么没做？
ticked|终于|chat|论文初稿|
share|实验考呢|ask|实验考|实验考占多少？
share|两个加起来|ask|实验考|实验考和论文一共占多少？
share|比期末多吗|ask|实验考|实验考和期末哪个占得多？
share|什么时候考|ask|实验考|实验考是什么时候？
share|不考能及格吗|ask|实验考|不考实验考还能及格吗？
share|我考了70|ask|实验考|实验考 70 分能拿多少分？
week|考什么|ask|论文|论文写什么？
week|前一周呢|ask||第8周讲什么？
week|那周有考试吗|ask||第9周有考试吗？
week|谁教的|ask||BIO110 是谁教的？
week|那节课我没去|chat||
late|三天呢|ask|论文|论文迟交三天扣多少？
late|最多能拖几天|ask|论文|论文最多能迟交几天？
score|论文要是60呢|ask|论文|论文 60 分能拿多少分？
score|那期末要多少才有75|ask|期末|期末要考多少才能总评 75？
score|这算好吗|ask|实验考|实验考 14 分算好吗？
score|那我现在有多少分了|ask|实验考|我现在一共拿了多少分？
need|不可能吧|chat|期末|
need|60的话呢|ask|期末|期末要考多少才能总评 60？
need|论文考得好会不会低一点|ask|论文|论文 90 分的话，期末要考多少才能总评 70？
parts|哪个最先|ask||哪一部分最先？
parts|一共几次考试|ask||BIO110 一共有几次考试？
app|我没看到那个按钮啊|app||那个按钮在哪里？
app|要钱吗|app||这个程序要钱吗？
app|找到了找到了|chat||
app|手机上呢|app||手机上能用吗？
text|加一句是因为堵车|text||把这段文字加一句：因为堵车。
text|别提考试的事|text||把这段文字里考试的事去掉。
text|随便一点，他是我朋友|text||把这段文字改得随意一点。
text|帮我发给他|outside||把消息发给他。
text|群里也写一条|text||给群里写一条同样的消息。
mail|说我附上了病假条|text||在邮件里加一句：附上了病假条。
mail|用英文写|text||用英文写这封邮件。
know|另一个呢|know||另一个是什么？
know|还是不懂|know||再用简单一点的话讲一遍。
know|出三道题考考我|text||出三道关于这个的练习题。
know|我课件里有吗|ask||我的资料里有这个吗？
sad|都不说一声|chat||
sad|换你你怎么办|know||这种情况该怎么办？
sad|不说了，明天有啥|ask||明天有什么安排？
clash|那把后面那个挪一下|order||把后面那个挪一下。
clash|没事我早点走|chat||
clash|哪个更久|ask||哪个时间更长？
plan|周日别排|order||学习计划里周日不排。
plan|有点紧啊|chat||
plan|再加一个小时实验考|order|实验考|加复习实验考，一个小时。
drop|另外那个留着|chat||
drop|任务也删了|order|论文初稿|删掉论文初稿。
|瑜伽改七点，项目会改三点半|order|瑜伽|把瑜伽改到晚上七点。 // 把项目会改到下午三点半。
|瑜伽挪到周四，论文延到下周一|order|瑜伽|把瑜伽改到周四。 // 把论文初稿改到下周一。
|瑜伽取消，六点到七点我洗衣服|order|瑜伽|删掉瑜伽。 // 加洗衣服，周三晚上六点到七点。
|项目会不开了，瑜伽改六点半开始|order|项目会|删掉项目会。 // 把瑜伽改到晚上六点半。
|周六九点到十一点合唱团，之前八点跟爸吃早饭|order||加合唱团，周六上午九点到十一点。 // 加跟爸吃早饭，周六早上八点。
|论文交了，周日前还有要交的吗|order|论文初稿|论文初稿做完了。 // 周日之前要交什么？
|论文发过去了，对了瑜伽几点|order|论文初稿|论文初稿做完了。 // 瑜伽是什么时候？
|周四前买张贺卡，周五前把礼物包好|order||加个任务：买贺卡，周四截止。 // 加个任务：包礼物，周五截止。
|打海报和订教室都得周三之前弄好|order||加个任务：打海报，周三截止。 // 加个任务：订教室，周三截止。
|项目会挪到周四了，会不会撞上什么|order|项目会|把项目会改到周四。 // 项目会跟别的有冲突吗？
|周日十一点早午饭，我得带蛋糕|order||加早午饭，周日上午十一点。 // 加个任务：带蛋糕，周日截止。
|周一四点到五点小提琴，接着家教到七点|order||加小提琴，周一下午四点到五点。 // 加家教，周一下午五点到七点。
|瑜伽改八点，名字也改成热瑜伽|order|瑜伽|把瑜伽改到晚上八点。 // 把瑜伽的名字改成热瑜伽。
|瑜伽换到大厅了，还晚十五分钟开始|order|瑜伽|瑜伽的地点写大厅。 // 把瑜伽推迟十五分钟。
|周二有啥，周三呢|ask||周二有什么？ // 周三有什么？
|生物谁教，期末占多少|ask||BIO110 是谁教的？ // 期末占多少？
|周五九点看医生，哦论文写完了|order||加看医生，周五上午九点。 // 论文初稿做完了。
|周二周四早上七点游泳|order||加游泳，周二早上七点。 // 加游泳，周四早上七点。
|这周瑜伽不去，项目会要两个小时|order|瑜伽|删掉瑜伽。 // 把项目会改成两个小时。
|瑜伽提到五点，七点跟小周喝东西|order|瑜伽|把瑜伽改到下午五点。 // 加跟小周喝东西，周三晚上七点。
|两个要交的：实验表周二，照片授权14号|order||加个任务：交实验表，周二截止。 // 加个任务：交照片授权，14号截止。
|我表弟周六两点到，周日带他去动物园|order||加表弟到，周六下午两点。 // 加去动物园，周日。
two|健身八点，吃饭十二点半|order|健身|把健身改到晚上八点。 // 把和阿杰吃饭改到中午十二点半。
two|两个都不要了|order|健身|不要健身这张卡片了。 // 不要和阿杰吃饭这张卡片了。
two|第二个写错了，是两点|order|和阿杰吃饭|把和阿杰吃饭改到下午两点。
two|头一个不要|order|健身|不要健身这张卡片了。
|瑜伽六点半，不是六点|order|瑜伽|把瑜伽改到晚上六点半。
|项目会是周四不是周二|order|项目会|把项目会改到周四。
|周三瑜伽去不了，周五吧|order|瑜伽|把瑜伽改到周五。
|项目会其实是三点|order|项目会|把项目会改到下午三点。
|论文截止 -> 周日|order|论文初稿|把论文初稿改到周日。
|瑜伽那天我记错了，是周四|order|瑜伽|把瑜伽改到周四。
|论文老师给延到12号了|order|论文初稿|把论文初稿改到12号。
|瑜伽这次晚两天|order|瑜伽|把瑜伽推迟两天。
|项目会要开到四点|order|项目会|把项目会的结束时间改到下午四点。
|项目会还是那天，上午十点|order|项目会|把项目会改到上午十点。
|瑜伽现在在二号教室|order|瑜伽|瑜伽的地点写二号教室。
|瑜伽只上四十五分钟|order|瑜伽|把瑜伽改成45分钟。
|跟项目组定了周四中午|order|项目会|把项目会改到周四中午。
|周二我排满了，项目会只能周四|order|项目会|把项目会改到周四。
|瑜伽放周日更好|order|瑜伽|把瑜伽改到周日。
|他们把瑜伽调到七点一刻了|order|瑜伽|把瑜伽改到晚上七点一刻。
moved|不对，8号|order|瑜伽|把瑜伽改到8号。
later|改三点半|order|项目会|把项目会改到下午三点半。
|今天早上真够呛。对了周六九点合唱团|order||加合唱团，周六上午九点。
|我妈说想我了，周日晚上六点跟她吃饭|order||加跟妈妈吃饭，周日晚上六点。
|在公交上打字，瑜伽还是周三吗|ask|瑜伽|瑜伽是什么时候？
|说来话长，瑜伽我只能八点去|order|瑜伽|把瑜伽改到晚上八点。
|把鱼加挪到周四|order|瑜伽|把瑜伽改到周四。
|轮文写完了|order|论文初稿|论文初稿做完了。
|周3有什么是|ask||周三有什么？
|论文写完了没|ask|论文初稿|论文初稿做完了吗？
|我是不是已经交了论文|ask|论文初稿|论文初稿做完了吗？
|周二三点我要去哪儿吗|ask||周二下午三点有什么？
|周三六点以后还有事没|ask||周三晚上六点以后有什么？
|明天中午前有事吗|ask||明天中午前有什么？
|瑜伽和项目会哪个更久|ask||瑜伽和项目会哪个更久？
|项目会完了到五点中间能喝杯咖啡不|ask|项目会|周二下午三点到五点有空吗？
|瑜伽在项目会前面还是后面|ask||瑜伽和项目会哪个在前？
|项目会当时说的是几号|ask|项目会|项目会是什么时候？
|这周还有瑜伽没|ask|瑜伽|日历里有瑜伽吗？
|这周一共几件事|ask||这周有什么？
""";
}
