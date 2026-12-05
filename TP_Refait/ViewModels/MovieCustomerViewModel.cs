using TP_Refait.Models;

namespace TP_Refait.ViewModels;

// TP1-Q5 : une vue n'accepte qu'un seul @model ; le ViewModel regroupe
// le film ET la liste des clients dans un seul objet.
// Les initialiseurs (= new()) évitent les avertissements de nullabilité (CS8618).
public class MovieCustomerViewModel
{
    public Movie Movie { get; set; } = new();
    public List<Customer> Customers { get; set; } = new();
}
