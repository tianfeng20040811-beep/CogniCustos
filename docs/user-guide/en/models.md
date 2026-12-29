---
title: Choose the local model, set up a cloud model
asks: how do I set up a cloud model; how do I choose the local model; how do I change the model; how do I configure models; where do I enter the api key; which model reads pictures; how do I use a bigger model; how do I switch to a larger model
order: 80
about: choosing a local model, entering the key of a cloud model
where: Settings (left) → Model configuration → Which model each role uses
also: how do I use a better model; which model is it using; which model are you using; which model do you use
---
1. Open **Settings** at the bottom left and go to **Model configuration**.
2. **Which model each role uses** lists the model for reasoning, vision, speech and the other roles; change one in its list and click **Test**.
3. A local model is Ollama or the built-in model; both run on this computer. Pictures are read only locally and never sent out. The first load on the graphics card can take about a minute.
4. For a cloud model, click **Add account** under **Cloud model**, enter the address (it usually ends at /v1), **Model name** and key, click **Test connection**, then **Save**.

With a cloud model, everything is checked on this computer before it is sent; see "The check before the cloud".
