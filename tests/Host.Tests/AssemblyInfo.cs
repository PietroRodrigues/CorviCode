// O FakeDriver usa output/input estáticos compartilhados entre apps; com
// paralelismo do xunit, testes baseados em driver poderiam competir pelo mesmo
// driver. A suíte é rápida (~2 s), então serializar não custa nada e elimina
// a intermitência.
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]