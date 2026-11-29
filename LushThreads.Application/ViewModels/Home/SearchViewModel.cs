using LushThreads.Domain.Entites;

namespace LushThreads.Application.ViewModels.Home
{
    public class SearchViewModel
    {
        public string SearchTerm { get; set; } = string.Empty;
        public List<Product> Results { get; set; } = new();
    }
}