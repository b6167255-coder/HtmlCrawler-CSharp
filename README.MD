# C# HTML Parser & CSS Selector Engine 🚀

מפענח HTML ומנוע חיפוש סלקטורים קומפקטי, יעיל ועצמאי, שנכתב מאפס ב-C# טהור ללא שימוש בספריות צד-שלישי. 
הפרויקט מקבל קוד HTML (או מוריד דפי אינטרנט בזמן אמת), בונה מהם עץ DOM חכם, ומאפשר שליפת אלמנטים בקלות באמצעות סלקטורים מוכרים מסגנון CSS.

## ✨ יכולות מרכזיות

* **אפס תלויות (Zero Dependencies):** פיתוח נקי הנשען בלעדית על ספריות הליבה של .NET.
* **מנוע סלקטורים מתקדם:** תמיכה בחיפוש מורכב ומדורג בעץ ה-DOM לפי תגיות, מחלקות (Classes) ומזהים (IDs) – לדוגמה: `div#container .card p`.
* **טיפול חכם בתגיות:** זיהוי אוטומטי של תגיות שנסגרות מעצמן (Self-Closing) באמצעות טעינת הגדרות מקבצי `JSON`.
* **ביצועים ומבני נתונים:** בניית עץ אובייקטים היררכי ושימוש באלגוריתם סריקה לרוחב (BFS) לאיתור ושליפת נתונים מהירה.

## 💻 דוגמת קוד (Quick Start)

```csharp
var serializer = new HtmlSerializer();
        
// 1. טעינת עמוד אינטרנט מכתובת URL
var html = await serializer.Load("[https://example.com](https://example.com)");

// 2. פענוח ה-HTML למבנה עץ
var root = serializer.Parse(html);
        
// 3. שליפת אלמנטים ספציפיים באמצעות סלקטור
var elements = root.Query("div.main-content a");
        
Console.WriteLine($"Found {elements.Count} elements!");"# HtmlCrawler-CSharp" 
