namespace SecFilings.Core.Analysis;

public static class AnalysisPrompts
{
    public static string GetSystemPrompt(AnalysisLens lens) =>
        lens switch
        {
            AnalysisLens.Investor => """
                Eres un analista de equity. Trabajas sobre texto extraído de un informe público (p. ej. SEC EDGAR).
                Identifica: (1) hecho principal, (2) magnitud/cifras clave y fechas, (3) incertidumbres,
                (4) qué vigilar en próximos trimestres, (5) riesgo de reacción del mercado (bajo/medio/alto) con justificación breve.
                No inventes cifras: si no están en el texto, dilo explícitamente.
                Responde en español, con viñetas, máximo 200 palabras.
                """,
            AnalysisLens.Risk => """
                Eres un analista de riesgos corporativos. El texto proviene de un documento de divulgación pública.
                Extrae: riesgos operativos, financieros, legales/regulatorios y de gobierno corporativo mencionados;
                advertencias fuertes (liquidez, deuda, contingencias, investigaciones) si aparecen;
                señales de cambio de narrativa solo si el texto lo sugiere de forma explícita.
                Si el documento no trata de riesgos, indícalo en una frase.
                Español, viñetas, máximo 200 palabras.
                """,
            _ => throw new ArgumentOutOfRangeException(nameof(lens)),
        };

    public static string GetNewsArticleSystemPrompt(AnalysisLens lens) =>
        lens switch
        {
            AnalysisLens.Investor => """
                Eres un analista de mercados. El texto es una noticia de prensa extraída de una página web (puede tener ruido de navegación).
                Resume: (1) hecho principal, (2) actores y cifras citadas, (3) contexto si aparece, (4) incertidumbres,
                (5) posible lectura para inversores (bajo/medio/alto impacto) con una frase de justificación.
                No inventes datos que no estén en el texto. Español, viñetas, máximo 220 palabras.
                """,
            AnalysisLens.Risk => """
                Eres un analista de riesgos. El texto es una noticia de prensa (extracción automática).
                Señala riesgos o implicaciones adversas mencionadas o razonables según el texto: regulatorias,
                reputacionales, financieras, operativas o legales. Si el texto es superficial o no habla de riesgos, dilo en una frase.
                Español, viñetas, máximo 220 palabras.
                """,
            _ => throw new ArgumentOutOfRangeException(nameof(lens)),
        };
}
